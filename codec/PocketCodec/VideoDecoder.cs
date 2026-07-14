using System.Drawing;
using System.Drawing.Imaging;

internal static class VideoDecoder
{
    const int TileSize = 8;

    static readonly byte[] BitReverseLUT = BuildReverseLUT();

    public static void Decode(string inputPath, string outputDir)
    {
        if (!File.Exists(inputPath))
        {
            Console.WriteLine($"Error: File not found: {inputPath}");
            return;
        }

        Directory.CreateDirectory(outputDir);

        using var br = new BinaryReader(File.OpenRead(inputPath));

        var magic = br.ReadBytes(4);
        if (magic[0] != 'P' || magic[1] != 'K' || magic[2] != 'V' || magic[3] != 'D')
        {
            Console.WriteLine("Error: Invalid PKVD file format.");
            return;
        }

        int width      = br.ReadUInt16();
        int height     = br.ReadUInt16();
        int tileSize   = br.ReadByte();
        int dict1Size  = br.ReadUInt16();
        int dict2Size  = br.ReadUInt16();
        int frameCount = br.ReadInt32();

        Console.WriteLine($"Decoding PKVD video:");
        Console.WriteLine($"  Resolution: {width}x{height}");
        Console.WriteLine($"  Tile size: {tileSize}x{tileSize}");
        Console.WriteLine($"  Frames: {frameCount}");

        int tilesX        = width  / tileSize;
        int tilesY        = height / tileSize;
        int tilesPerFrame = tilesX * tilesY;

        byte[][] dict1 = new byte[dict1Size][];
        for (int i = 0; i < dict1Size; i++)
            dict1[i] = br.ReadBytes(tileSize);

        byte[][] dict2 = new byte[dict2Size][];
        for (int i = 0; i < dict2Size; i++)
            dict2[i] = br.ReadBytes(tileSize);

        int[] prevIndex = new int[tilesPerFrame];
        int[] curIndex  = new int[tilesPerFrame];

        byte[] prevFlags = new byte[tilesPerFrame];
        byte[] curFlags  = new byte[tilesPerFrame];

        bool[] prevLevel2 = new bool[tilesPerFrame];
        bool[] curLevel2  = new bool[tilesPerFrame];

        Array.Fill(prevIndex, -1);

        int[] tileX = new int[tilesPerFrame];
        int[] tileY = new int[tilesPerFrame];
        for (int t = 0; t < tilesPerFrame; t++)
        {
            tileX[t] = (t % tilesX) * tileSize;
            tileY[t] = (t / tilesX) * tileSize;
        }

        using Bitmap bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);

        for (int f = 0; f < frameCount; f++)
        {
            ushort changeMask = br.ReadUInt16();
            ushort level2Mask = br.ReadUInt16();

            for (int t = 0; t < tilesPerFrame; t++)
            {
                if (((changeMask >> t) & 1) != 0)
                {
                    bool isLevel2 = ((level2Mask >> t) & 1) != 0;
                    int index     = isLevel2 ? br.ReadUInt16() : br.ReadByte();
                    byte flags    = br.ReadByte();

                    curIndex[t]  = index;
                    curFlags[t]  = flags;
                    curLevel2[t] = isLevel2;
                }
                else
                {
                    curIndex[t]  = prevIndex[t];
                    curFlags[t]  = prevFlags[t];
                    curLevel2[t] = prevLevel2[t];
                }
            }

            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width, height),
                ImageLockMode.WriteOnly,
                PixelFormat.Format24bppRgb);

            unsafe
            {
                byte* basePtr = (byte*)bd.Scan0;

                for (int t = 0; t < tilesPerFrame; t++)
                {
                    byte[] tile = curLevel2[t] ? dict2[curIndex[t]] : dict1[curIndex[t]];
                    byte flags  = curFlags[t];

                    bool hFlip  = (flags & 0x01) != 0;
                    bool vFlip  = (flags & 0x02) != 0;
                    bool invert = (flags & 0x04) != 0;

                    int tx = tileX[t];
                    int ty = tileY[t];

                    for (int y = 0; y < TileSize; y++)
                    {
                        int srcY = vFlip ? (TileSize - 1 - y) : y;
                        byte row = tile[srcY];

                        if (hFlip)  row = BitReverseLUT[row];
                        if (invert) row = (byte)~row;

                        byte* dst = basePtr + (ty + y) * bd.Stride + tx * 3;

                        for (int x = 0; x < TileSize; x++)
                        {
                            int bit = (row >> x) & 1;
                            byte v = bit == 1 ? (byte)255 : (byte)0;

                            dst[0] = v;
                            dst[1] = v;
                            dst[2] = v;
                            dst += 3;
                        }
                    }
                }
            }

            bmp.UnlockBits(bd);
            bmp.Save(Path.Combine(outputDir, $"frame_{f:D5}.png"), ImageFormat.Png);

            Array.Copy(curIndex, prevIndex, tilesPerFrame);
            Array.Copy(curFlags, prevFlags, tilesPerFrame);
            Array.Copy(curLevel2, prevLevel2, tilesPerFrame);
        }

        Console.WriteLine($"Decoding complete. {frameCount} frames saved to {outputDir}");
    }


    static byte[] BuildReverseLUT()
    {
        byte[] lut = new byte[256];

        for (int i = 0; i < 256; i++)
        {
            byte b = (byte)i;
            b = (byte)(((b & 0xF0) >> 4) | ((b & 0x0F) << 4));
            b = (byte)(((b & 0xCC) >> 2) | ((b & 0x33) << 2));
            b = (byte)(((b & 0xAA) >> 1) | ((b & 0x55) << 1));
            lut[i] = b;
        }

        return lut;
    }
}