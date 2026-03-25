import argparse
import configparser
import os
import re
import struct
import sys
from pathlib import Path

SHIFT_JIS_PUNCT = ",.:;?!^_-/\\~|()[]{}+-=<>\'\"$%#&*@"
SHIFT_JIS_PUNCT_CODE = [
    0x43, 0x44, 0x46, 0x47, 0x48, 0x49, 0x4F, 0x51,
    0x5D, 0x5E, 0x5F, 0x60, 0x62, 0x69, 0x6A, 0x6D,
    0x6E, 0x6F, 0x70, 0x7B, 0x7C, 0x81, 0x83, 0x84,
    0x8C, 0x8D, 0x90, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97,
]

ALIAS_RE = re.compile(r"^[A-Za-z_][A-Za-z0-9_]*$")

MAX_VIEWER_FRAMES = 65535


def die(msg):
    print(msg, file=sys.stderr)
    sys.exit(1)


def ascii_to_shift_jis_bytes(text):
    out = bytearray()
    for ch in text:
        if ch == " ":
            out.extend([0x81, 0x40])
        elif "0" <= ch <= "9":
            out.extend([0x82, 0x4F + (ord(ch) - ord("0"))])
        elif "A" <= ch <= "Z":
            out.extend([0x82, 0x60 + (ord(ch) - ord("A"))])
        elif "a" <= ch <= "z":
            out.extend([0x82, 0x81 + (ord(ch) - ord("a"))])
        else:
            idx = SHIFT_JIS_PUNCT.find(ch)
            if idx == -1:
                die("Unsupported character in title: %r" % ch)
            out.extend([0x81, SHIFT_JIS_PUNCT_CODE[idx]])
    return out


def write_title_inc(path, title):
    sjis = ascii_to_shift_jis_bytes(title)
    if len(sjis) > 64:
        die("Title too long (max 32 ASCII chars)")

    sjis_len = len(sjis)
    padding_bytes = 64 - sjis_len
    
    lines = ["\t/* %s */" % title]
    lines.append("\t.ascii\t\"" + "".join("\\x%02X" % b for b in sjis) + "\"")
    
    if padding_bytes > 0:
        padding_words = padding_bytes // 2
        lines.append("\t.hword\t" + ",".join(["0"] * padding_words))

    path.write_text("\n".join(lines) + "\n", encoding="ascii")


def reverse_bits_32(x):
    x = ((x & 0x55555555) << 1) | ((x >> 1) & 0x55555555)
    x = ((x & 0x33333333) << 2) | ((x >> 2) & 0x33333333)
    x = ((x & 0x0F0F0F0F) << 4) | ((x >> 4) & 0x0F0F0F0F)
    x = ((x & 0x00FF00FF) << 8) | ((x >> 8) & 0x00FF00FF)
    x = (x << 16) | (x >> 16)
    return x & 0xFFFFFFFF


def byte_swap_32(x):
    return struct.unpack("<I", struct.pack(">I", x & 0xFFFFFFFF))[0]


def transform_mono_icon(data):
    if len(data) != 128:
        die("Mono icon must be 128 bytes (32x32 1bpp), got %d bytes" % len(data))
    
    out = bytearray()
    for row in range(32):
        row_offset = row * 4
        row_bytes = data[row_offset:row_offset + 4]
        a = row_bytes[0] | (row_bytes[1] << 8) | (row_bytes[2] << 16) | (row_bytes[3] << 24)
        b = reverse_bits_32(a) ^ 0xFFFFFFFF
        b = byte_swap_32(b)
        out.extend(struct.pack("<I", b))
    return bytes(out)


def find_frame_files(folder):
    folder = Path(folder)
    if not folder.exists():
        return []
    
    frames = []
    for f in sorted(folder.glob("frame_*.bin")):
        match = re.match(r"frame_(\d+)\.bin", f.name)
        if match:
            frames.append((int(match.group(1)), f))
    
    frames.sort()
    return [f for _, f in frames]


def get_icon_display_flag(frame_count):
    """Map frame count to PS1 icon display flag"""
    if frame_count == 1:
        return 0x11
    elif frame_count == 2:
        return 0x12
    elif frame_count == 3:
        return 0x13
    else:
        die("Invalid PS1 icon frame count: %d (must be 1-3)" % frame_count)


def write_icon_metadata_s(path, ps1_frame_count, viewer_frame_count, exec_icon_entries):
    lines = [
        "\t.set ICON_DISPLAY_FLAG, 0x%02X" % get_icon_display_flag(ps1_frame_count),
        "\t.set VIEWER_FRAME_COUNT, 0x%04X" % viewer_frame_count,
        "\t.set EXEC_ICON_ENTRIES, 0x%02X" % exec_icon_entries,
    ]
    path.write_text("\n".join(lines) + "\n", encoding="ascii")


def write_icon_data_s(path, ps1_frame_count, viewer_frame_count, exec_icon_data, out_dir):
    lines = [
        "IconPS:",
        "\t.incbin\t\"build/ps1_palette.bin\"",
    ]
    
    for i in range(ps1_frame_count):
        lines.append("\t.incbin\t\"build/ps1_frame_%d.bin\"" % i)
    
    lines.append("")
    lines.append("IconPK:")
    for i in range(viewer_frame_count):
        lines.append("\t.incbin\t\"build/pocketstation_viewer_frame_%d.bin\"" % i)

    if exec_icon_data:
        lines.append("")
        for frame_count, anim_delay, label in exec_icon_data:
            lines.append("\t.hword\t%d" % frame_count)
            lines.append("\t.hword\t%d" % anim_delay)
            lines.append("\t.word\t%s" % label)

    out_dir_path = Path(out_dir)
    added_labels = set()
    
    for frame_count, anim_delay, label in exec_icon_data:
        if label == "IconPK":
            continue
        
        if label in added_labels:
            continue
        added_labels.add(label)
        
        lines.append("")
        lines.append("%s:" % label)
        
        if label.startswith("IconExecSet"):
            set_idx = int(label.replace("IconExecSet", ""))
            frames = sorted(out_dir_path.glob("pocketstation_executable_set%d_frame_*.bin" % set_idx))
            for frame_file in frames:
                lines.append("\t.incbin\t\"build/%s\"" % frame_file.name)
        elif label == "IconExec":
            frames = sorted(out_dir_path.glob("pocketstation_executable_frame_*.bin"))
            if frames:
                for frame_file in frames:
                    lines.append("\t.incbin\t\"build/%s\"" % frame_file.name)
            else:
                if (out_dir_path / "pocketstation_executable_icon.bin").exists():
                    lines.append("\t.incbin\t\"build/pocketstation_executable_icon.bin\"")
    
    path.write_text("\n".join(lines) + "\n", encoding="ascii")


def write_assets_mk(path, out_dir, data_entries):
    lines = [
        "DATA_FILES :=",
        "DATA_OBJECTS :=",
        "ASSET_HEADER := %s" % (out_dir / "assets.h").as_posix(),
        "",
    ]

    for alias, data_path in data_entries:
        rel = Path(data_path)
        if rel.parts[0] != "data":
            die("Data asset must live under data/: %s" % data_path)
        rel = Path(*rel.parts[1:])
        obj = out_dir / "data" / (rel.as_posix() + ".o")
        lines.append("DATA_FILES += %s" % data_path)
        lines.append("DATA_OBJECTS += %s" % obj.as_posix())

    path.write_text("\n".join(lines) + "\n", encoding="ascii")


def write_project_mk(path, project_name, title, file_id):
    def esc(value):
        return value.replace("\\", "\\\\").replace("#", "\\#")

    lines = [
        "PROJECT_NAME := %s" % esc(project_name),
        "PROJECT_TITLE := %s" % esc(title),
        "PROJECT_FILE_ID := %s" % esc(file_id),
    ]
    path.write_text("\n".join(lines) + "\n", encoding="ascii")


def write_assets_header(path, assets):
    lines = [
        "#pragma once",
        "#include <stddef.h>",
        "#include <stdint.h>",
        "",
        "typedef struct {",
        "    const uint8_t *start;",
        "    const uint8_t *end;",
        "} asset_blob_t;",
        "",
        "#define ASSET_SIZE(asset_blob) ((size_t)((asset_blob).end - (asset_blob).start))",
        "",
    ]

    for alias, sym in assets:
        lines.append("extern const uint8_t asset_%s_start[] asm(\"_binary_%s_start\");" % (alias, sym))
        lines.append("extern const uint8_t asset_%s_end[] asm(\"_binary_%s_end\");" % (alias, sym))
        lines.append("static const asset_blob_t asset_%s = { asset_%s_start, asset_%s_end };" % (alias, alias, alias))
        lines.append("")

    path.write_text("\n".join(lines) + "\n", encoding="ascii")


def sanitize_project_name(name):
    name = name.strip().replace(" ", "_")
    if not name:
        return "pocketstation-template"
    return re.sub(r"[^A-Za-z0-9_\-]", "_", name)


def make_symbol_for_path(path_text):
    symbol = re.sub(r"[^A-Za-z0-9]", "_", path_text)
    return symbol


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--config", required=True)
    parser.add_argument("--out-dir", required=True)
    args = parser.parse_args()

    config_path = Path(args.config)
    if not config_path.exists():
        die("Config file not found: %s" % config_path)

    config = configparser.ConfigParser(interpolation=None)
    config.read(args.config)

    project = config["project"] if config.has_section("project") else {}
    project_name = sanitize_project_name(project.get("name", "pocketstation-template"))
    title = project.get("title", project_name)
    file_id = project.get("file_id", "BISCEDP-0000TEMPLATE")

    icons_section = config["icons"] if config.has_section("icons") else {}
    
    out_dir = Path(args.out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    
    ps1_dir = Path(icons_section.get("ps1_dir", "assets/icons/ps1"))
    if not ps1_dir.exists():
        die("PS1 icon directory not found: %s" % ps1_dir)
    
    palette_path = ps1_dir / "palette.bin"
    if not palette_path.exists():
        die("Palette file not found: %s" % palette_path)
    
    palette_data = palette_path.read_bytes()
    if len(palette_data) != 32:
        die("Palette must be exactly 32 bytes, got %d" % len(palette_data))
    
    palette_out_path = Path(args.out_dir) / "ps1_palette.bin"
    palette_out_path.write_bytes(palette_data)
    
    ps1_frames_list = find_frame_files(ps1_dir)
    if not ps1_frames_list:
        die("No PS1 icon frames found in %s (looking for frame_0.bin, frame_1.bin, ...)" % ps1_dir)
    
    ps1_frame_count = len(ps1_frames_list)
    if ps1_frame_count > 3:
        die("Too many PS1 icon frames: %d (max 3)" % ps1_frame_count)
    
    for i, frame_path in enumerate(ps1_frames_list):
        data = frame_path.read_bytes()
        if len(data) != 128:
            die("PS1 frame %d must be 128 bytes, got %d" % (i, len(data)))
        out_path = Path(args.out_dir) / ("ps1_frame_%d.bin" % i)
        out_path.write_bytes(data)
    
    pocketstation_viewer_icon = icons_section.get("pocketstation_viewer_icon", "assets/icons/pocketstation_viewer")
    pocketstation_viewer_path = Path(pocketstation_viewer_icon)
    
    if pocketstation_viewer_path.is_dir():
        pocketstation_viewer_frames_list = find_frame_files(pocketstation_viewer_path)
        if not pocketstation_viewer_frames_list:
            die("No pocketstation viewer icon frames found in %s" % pocketstation_viewer_path)
    else:
        pocketstation_viewer_frames_list = [pocketstation_viewer_path]
    
    pocketstation_viewer_frame_count = len(pocketstation_viewer_frames_list)
    if pocketstation_viewer_frame_count > MAX_VIEWER_FRAMES:
        print("WARNING: Pocketstation viewer icon has %d frames (max %d), clamping" % (pocketstation_viewer_frame_count, MAX_VIEWER_FRAMES), file=sys.stderr)
        pocketstation_viewer_frame_count = MAX_VIEWER_FRAMES
        pocketstation_viewer_frames_list = pocketstation_viewer_frames_list[:pocketstation_viewer_frame_count]
    
    for i, frame_path in enumerate(pocketstation_viewer_frames_list):
        data = frame_path.read_bytes()
        if len(data) != 128:
            die("Pocketstation viewer icon frame %d must be 128 bytes, got %d" % (i, len(data)))
        transformed = transform_mono_icon(data)
        out_path = Path(args.out_dir) / ("pocketstation_viewer_frame_%d.bin" % i)
        out_path.write_bytes(transformed)
    
    pocketstation_executable_icon = icons_section.get("pocketstation_executable_icon", "assets/icons/pocketstation_executable")
    pocketstation_executable_anim_delay = int(icons_section.get("pocketstation_executable_anim_delay", "6"))

    pocketstation_executable_path = Path(pocketstation_executable_icon)
    exec_icon_data = []
    
    if pocketstation_executable_path.is_dir():
        set_folders = sorted([d for d in pocketstation_executable_path.glob("set_*") if d.is_dir()])
        
        if set_folders:
            for set_idx, set_folder in enumerate(set_folders):
                frames = find_frame_files(set_folder)
                if frames:
                    frame_count = len(frames)
                    for frame_idx, frame_path in enumerate(frames):
                        data = frame_path.read_bytes()
                        if len(data) != 128:
                            die("Pocketstation executable icon set %d frame %d must be 128 bytes, got %d" % (set_idx, frame_idx, len(data)))
                        transformed = transform_mono_icon(data)
                        out_path = Path(args.out_dir) / ("pocketstation_executable_set%d_frame_%d.bin" % (set_idx, frame_idx))
                        out_path.write_bytes(transformed)
                    
                    label = "IconExecSet%d" % set_idx
                    exec_icon_data.append((frame_count, pocketstation_executable_anim_delay, label))
        else:
            frames = find_frame_files(pocketstation_executable_path)
            if frames:
                frame_count = len(frames)
                for frame_idx, frame_path in enumerate(frames):
                    data = frame_path.read_bytes()
                    if len(data) != 128:
                        die("Pocketstation executable icon frame %d must be 128 bytes, got %d" % (frame_idx, len(data)))
                    transformed = transform_mono_icon(data)
                    out_path = Path(args.out_dir) / ("pocketstation_executable_frame_%d.bin" % frame_idx)
                    out_path.write_bytes(transformed)
                
                exec_icon_data.append((frame_count, pocketstation_executable_anim_delay, "IconExec"))
    else:
        if pocketstation_executable_path.exists():
            data = pocketstation_executable_path.read_bytes()
            if len(data) != 128:
                die("Pocketstation executable icon must be 128 bytes, got %d" % len(data))
            
            transformed = transform_mono_icon(data)
            out_path = Path(args.out_dir) / "pocketstation_executable_icon.bin"
            out_path.write_bytes(transformed)
            
            exec_icon_data.append((1, pocketstation_executable_anim_delay, "IconExec"))
    
    if not exec_icon_data:
        exec_icon_data.append((pocketstation_viewer_frame_count, pocketstation_executable_anim_delay, "IconPK"))
    
    data_section = config["data"] if config.has_section("data") else {}
    data_entries = []
    header_assets = []

    for alias, path_text in data_section.items():
        alias = alias.strip()
        path_text = path_text.strip()
        if not ALIAS_RE.match(alias):
            die("Invalid data alias: %s" % alias)
        if not Path(path_text).exists():
            die("Data file not found: %s" % path_text)

        symbol = make_symbol_for_path(path_text)
        data_entries.append((alias, path_text))
        header_assets.append((alias, symbol))

    write_title_inc(out_dir / "title.inc", title)
    write_icon_metadata_s(out_dir / "icon_metadata.s", ps1_frame_count, pocketstation_viewer_frame_count, len(exec_icon_data))
    write_icon_data_s(out_dir / "icon_data.s", ps1_frame_count, pocketstation_viewer_frame_count, exec_icon_data, args.out_dir)
    write_assets_header(out_dir / "assets.h", header_assets)
    write_assets_mk(out_dir / "assets.mk", out_dir, data_entries)
    write_project_mk(out_dir / "project.mk", project_name, title, file_id)


if __name__ == "__main__":
    main()

