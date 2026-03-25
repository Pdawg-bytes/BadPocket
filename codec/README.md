# PocketCodec

High-compression video and audio encoder/decoder for the Sony PocketStation.

## Features

- **Video Codec (PKVD)**: Encodes 32x32 monochrome video frames using tile-based compression with K-means dictionary learning
- **Audio Codec (PKMF)**: Encodes MIDI files with compact delta-time encoding and event compression + quantization options

# Usage

## Video Encoding

Encode a directory of `.raw` frame files to PKVD format:

```bash
PocketCodec encode video <frames-directory> <output.bin>
```

**Example:**
```bash
PocketCodec encode video ./frames ./output.bin
```

**Input Requirements:**
- Frames must be in `.raw` format (monochrome 1bpp)
- Each frame must be exactly 128 bytes (32x32 pixels at 1 bit per pixel)
- Files will be processed in alphabetical order

**To prepare frames with ffmpeg:**
```bash
# Scale and convert to monochrome
ffmpeg -i video.mp4 -filter_complex "[0:v]scale=32:32:flags=neighbor,format=rgb24[v];color=white:s=16x16:d=1,geq=r='if(eq(X,0)*eq(Y,0),0,255)':g='if(eq(X,0)*eq(Y,0),0,255)':b='if(eq(X,0)*eq(Y,0),0,255)'[pal];[v][pal]paletteuse=dither=bayer:bayer_scale=0" -pix_fmt monob -f image2 frames/frame_%05d.raw
```

## Video Decoding

Decode PKVD format to PNG frames:

```bash
PocketCodec decode video <input.bin> <output-directory>
```

**Example:**
```bash
PocketCodec decode video ./output.bin ./decoded_frames
```

<br/>

## Audio Encoding

Encode MIDI files to PKMF format:

```bash
PocketCodec encode audio <input.mid> <output.pkmf> [options]
```

**Options:**
- `--quantize <value>`: Timing quantization (0=none, higher=more compression, default: 0)
- `--start-delay <ms>`: Start delay in milliseconds (default: 0)
- `--music-channel <channel>`: Music channel number (default: auto-detect)
- `--perc-channel <channel>`: Percussion channel number (default: 9)

**Examples:**
```bash
# Basic encoding
PocketCodec encode audio input.mid output.pkmf

# With quantization for better compression
PocketCodec encode audio input.mid output.pkmf --quantize 8

# With start delay
PocketCodec encode audio input.mid output.pkmf --start-delay 500 --quantize 4
```

## Audio Decoding

Decode PKMF format back to MIDI:

```bash
PocketCodec decode audio <input.pkmf> <output.mid>
```

**Example:**
```bash
PocketCodec decode audio output.pkmf decoded.mid
```

## Format Specifications

### PKVD (Video Format)

- **Header**: Magic bytes "PKVD" + resolution + tile info + frame count
- **Dictionaries**: Two tile dictionaries learned via K-means
- **Frame Data**: Change masks + tile indices + transformation flags
- **Compression**: Exploits temporal coherence and tile reuse

### PKMF (Audio Format)

- **Header**: Magic bytes "PKMF" + tempo + ticks per beat + note range
- **Events**: Delta-time encoding + event type + note data