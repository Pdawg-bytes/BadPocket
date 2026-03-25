import sys
from pathlib import Path


def die(msg):
    print(msg, file=sys.stderr)
    sys.exit(1)


def pad_command(args):
    if len(args) != 1:
        die("Usage: mctools.py pad mcfile.bin")

    path = Path(args[0])
    if not path.exists():
        die("Input file not found: %s" % path)

    data = bytearray(path.read_bytes())
    if len(data) < 2 or data[0] != ord("S") or data[1] != ord("C"):
        die("Bad MemoryCard file format")

    size = len(data)
    blocks = (size + 8191) >> 13
    data[3] = blocks
    padded_size = blocks << 13

    if padded_size > len(data):
        data.extend([0] * (padded_size - len(data)))

    path.write_bytes(bytes(data[:padded_size]))


def mcs_command(args):
    if len(args) != 3:
        die("Usage: mctools.py mcs FileID input.bin output.mcs")

    file_id = args[0]
    in_path = Path(args[1])
    out_path = Path(args[2])

    data = bytearray(128 * 1025)
    if not in_path.exists():
        die("Input file not found: %s" % in_path)

    raw = in_path.read_bytes()
    data[128:128 + len(raw)] = raw

    if data[128] != ord("S") or data[129] != ord("C"):
        die("Bad MemoryCard BIN file format")

    size = len(raw)
    blocks = (size + 8191) >> 13
    data[128 + 3] = blocks
    size = blocks << 13

    data[0] = 0x51
    data[4] = (size >> 0) & 0xFF
    data[5] = (size >> 8) & 0xFF
    data[6] = (size >> 16) & 0xFF
    data[7] = (size >> 24) & 0xFF
    data[8] = 1

    file_id_bytes = file_id.encode("ascii", "replace")[:20]
    data[10:10 + len(file_id_bytes)] = file_id_bytes

    xor = 0
    for i in range(127):
        xor ^= data[i]
    data[127] = xor

    out_path.write_bytes(bytes(data[:128 + size]))


def main():
    if len(sys.argv) < 2:
        die("Usage: mctools.py {pad|mcs} [args...]")

    command = sys.argv[1]
    args = sys.argv[2:]

    if command == "pad":
        pad_command(args)
    elif command == "mcs":
        mcs_command(args)
    else:
        die("Unknown command: %s\nAvailable commands: pad, mcs" % command)


if __name__ == "__main__":
    main()
