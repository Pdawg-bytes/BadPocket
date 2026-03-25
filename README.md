# Bad Apple!! on the PocketStation
A full playback of Bad Apple!! on the Sony PocketStation, with synchronized video and audio.

- Platform: ARM7TDMI @ up to 8MHz
- Storage limit: <120KB total
- Includes: custom video + audio codec (encoder/decoder) and player


## Repository Structure
- `/`: PocketStation player code (BadPocket).
- `/codec`: PocketCodec (custom video/audio codec). This will be moved elsewhere later!

## Building
**Windows Setup (Recommended MSYS2 + MinGW):**
1. Install MSYS2
2. Open the MSYS2 MINGW64 terminal and run `pacman -Syu`.
3. Install required packages:
    ```sh
    pacman -S \
        mingw-w64-x86_64-python \
        mingw-w64-x86_64-make \
        mingw-w64-x86_64-arm-none-eabi-gcc \
        mingw-w64-x86_64-arm-none-eabi-binutils
    ```
4. Build by running `make` in the root project directory.

**macOS:**
1. Install dependencies via Homebrew:
    ```sh
    brew install python
    brew install arm-none-eabi-gcc
    ```
2. Build by running `make` in the root project directory.

**Linux (Debian-based):**
1. Install dependencies:
    ```sh
    sudo apt install python3 \
        gcc-arm-none-eabi \
        binutils-arm-none-eabi \
        make
    ```
2. Build by running `make` in the root project directory.

## Build Output
A completed build outputs:
- `build/<project>.elf`: linked executable
- `build/<project>.bin`: raw binary
- `build/<project>.mcs`: PocketStation-compatible memory card for use in software like MemcardRex.

To remove all generated files, run `make clean`.


## Important Notes
### PocketCodec
PocketCodec is currently included directly in this repository for convenience.
It is intended to become a standalone project and will be split into its own repository in the future.

### PocketStation SDK (WIP)
This project currently uses an internal library (`pocketlib.h`) for interacting with the hardware.
A new, more complete PocketStation SDK is in development and will replace `pocketlib.h` in the future.  
This repository will be updated to use the new SDK once it is ready.

## Status
This is an early research/demo project and I'm planning to move a lot of code surrounding it into the aforementioned upcoming SDK.
It is being shared in its current form so others can explore and experiment with it.

## License
BSD 3-Clause "New" or "Revised" License

## Credits
- Bad Apple!! PV original video
- Touhou Project (ZUN)