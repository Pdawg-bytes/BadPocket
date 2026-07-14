using System.Numerics;
using System.Runtime.CompilerServices;

static class VideoEncoder
{
    const int Width    = 32;
    const int Height   = 32;
    const int TileSize = 8;

    const int TilesX        = Width / TileSize;
    const int TilesY        = Height / TileSize;
    const int TilesPerFrame = TilesX * TilesY;

    const int Dict1Size = 256;
    const int Dict2Size = 768;

    const int KMeansIterations    = 30;
    const int Level1ToleranceBits = 4;

    static readonly byte[][] TilePool = InitTilePool();
    static readonly byte[] TransformScratch = new byte[TileSize];

    public static void Encode(string framesPath, string outPath)
    {
        if (!Directory.Exists(framesPath))
        {
            Console.WriteLine($"Error: Directory not found: {framesPath}");
            return;
        }

        string[] files = Directory.GetFiles(framesPath, "*.raw").OrderBy(f => f).ToArray();

        if (files.Length == 0)
        {
            Console.WriteLine("No .raw frames found.");
            return;
        }

        List<byte[]> frames1bpp = new(files.Length);
        foreach (var file in files)
        {
            byte[] gray = File.ReadAllBytes(file);
            if ((gray.Length * 8) != Width * Height)
            {
                Console.WriteLine($"Skipping {file}: expected {Width * Height / 8} bytes, got {gray.Length}");
                continue;
            }
            frames1bpp.Add(gray);
        }

        int frameCount = frames1bpp.Count;
        Console.WriteLine($"Loaded {frameCount} frames");

        List<byte[]> allTiles = new(frameCount * TilesPerFrame);
        foreach (var frame in frames1bpp)
        {
            byte[][] tiles = ExtractTiles(frame, TilePool);
            for (int i = 0; i < TilesPerFrame; i++)
                allTiles.Add(CanonicalizeTile(tiles[i]));
        }

        Console.WriteLine($"Building dictionary 1 from {allTiles.Count} tiles");
        byte[][] dict1 = BuildDictionary(allTiles, Dict1Size, KMeansIterations);

        List<byte[]> badTiles = [];
        int totalTiles = 0;

        foreach (var frame in frames1bpp)
        {
            byte[][] tiles = ExtractTiles(frame, TilePool);
            for (int i = 0; i < TilesPerFrame; i++)
            {
                totalTiles++;
                int bestDist = FindBestMatchDistance(dict1, tiles[i], out _, out _);
                if (bestDist > Level1ToleranceBits)
                    badTiles.Add(CanonicalizeTile(tiles[i]));
            }
        }

        byte[][] dict2;
        if (badTiles.Count > 0)
        {
            Console.WriteLine($"Building dictionary 2 from {badTiles.Count} bad tiles");
            dict2 = BuildDictionary(badTiles, Dict2Size, KMeansIterations);
        }
        else
        {
            Console.WriteLine("No bad tiles found, mirroring dictionary 1");
            dict2 = new byte[Dict2Size][];
            for (int i = 0; i < Dict2Size; i++)
                dict2[i] = (byte[])dict1[i % Dict1Size].Clone();
        }

        long totalChangedTiles = 0;
        long totalLevel2Tiles  = 0;

        using BinaryWriter bw = new(File.Create(outPath));
        WriteHeader(bw, frameCount);

        for (int i = 0; i < Dict1Size; i++)
            bw.Write(dict1[i]);

        for (int i = 0; i < Dict2Size; i++)
            bw.Write(dict2[i]);

        int[]  prevIndex  = new int[TilesPerFrame];
        byte[] prevFlags  = new byte[TilesPerFrame];
        bool[] prevLevel2 = new bool[TilesPerFrame];

        Array.Fill(prevIndex, -1);

        int[]  indicesThisFrame = new int[TilesPerFrame];
        byte[] flagsThisFrame   = new byte[TilesPerFrame];
        bool[] level2ThisFrame  = new bool[TilesPerFrame];

        for (int f = 0; f < frameCount; f++)
        {
            byte[][] tiles = ExtractTiles(frames1bpp[f], TilePool);

            ushort changeMask = 0;
            ushort level2Mask = 0;

            for (int t = 0; t < TilesPerFrame; t++)
            {
                int best1Dist = FindBestMatchDistance(dict1, tiles[t], out int best1Index, out byte best1Flags);

                int  chosenIndex;
                byte chosenFlags;
                bool useLevel2;

                if (best1Dist <= Level1ToleranceBits)
                {
                    chosenIndex = best1Index;
                    chosenFlags = best1Flags;
                    useLevel2   = false;
                }
                else
                {
                    FindBestMatchDistance(dict2, tiles[t], out chosenIndex, out chosenFlags);
                    useLevel2 = true;
                }

                indicesThisFrame[t] = chosenIndex;
                flagsThisFrame[t]   = chosenFlags;
                level2ThisFrame[t]  = useLevel2;

                if (prevIndex[t] != chosenIndex || prevFlags[t] != chosenFlags || prevLevel2[t] != useLevel2)
                {
                    changeMask |= (ushort)(1 << t);
                    if (useLevel2)
                        level2Mask |= (ushort)(1 << t);
                }
            }

            int changed     = BitOperations.PopCount(changeMask);
            int level2Count = BitOperations.PopCount(level2Mask);

            totalChangedTiles += changed;
            totalLevel2Tiles  += level2Count;

            bw.Write(changeMask);
            bw.Write(level2Mask);

            for (int t = 0; t < TilesPerFrame; t++)
            {
                if (((changeMask >> t) & 1) != 0)
                {
                    if (level2ThisFrame[t])
                        bw.Write((ushort)indicesThisFrame[t]);
                    else
                        bw.Write((byte)indicesThisFrame[t]);

                    bw.Write(flagsThisFrame[t]);
                }
            }

            Array.Copy(indicesThisFrame, prevIndex, TilesPerFrame);
            Array.Copy(flagsThisFrame, prevFlags, TilesPerFrame);
            Array.Copy(level2ThisFrame, prevLevel2, TilesPerFrame);
        }

        Console.WriteLine($"\nEncoding complete.");
        Console.WriteLine($"Output:            {outPath}");
        Console.WriteLine($"Frames:            {frameCount}");
        Console.WriteLine($"Avg changed tiles: {(double)totalChangedTiles / frameCount:0.00} ({(double)totalChangedTiles / (frameCount * TilesPerFrame) * 100:0.00}%)");
        Console.WriteLine($"Avg level-2 tiles: {(double)totalLevel2Tiles / frameCount:0.00} ({(double)totalLevel2Tiles / (frameCount * TilesPerFrame) * 100:0.00}%)");
    }


    static byte[][] ExtractTiles(byte[] frame1bpp, byte[][] tiles)
    {
        int idx = 0;
        for (int ty = 0; ty < TilesY; ty++)
        {
            for (int tx = 0; tx < TilesX; tx++)
            {
                ExtractTileInto(frame1bpp, tx * TileSize, ty * TileSize, tiles[idx++]);
            }
        }
        return tiles;
    }

    static void ExtractTileInto(byte[] frame, int x, int y, byte[] tile)
    {
        for (int row = 0; row < TileSize; row++)
        {
            byte rowBits = 0;
            for (int col = 0; col < TileSize; col++)
            {
                int px = x + col;
                int py = y + row;
                int bitIndex = py * Width + px;

                int byteIndex = bitIndex >> 3;
                int bitInByte = 7 - (bitIndex & 7);

                int bit  = (frame[byteIndex] >> bitInByte) & 1;
                rowBits |= (byte)(bit << col);
            }

            tile[row] = rowBits;
        }
    }


    static void TransformTile(byte[] src, byte flags, byte[] dst)
    {
        bool hFlip  = (flags & 0x01) != 0;
        bool vFlip  = (flags & 0x02) != 0;
        bool invert = (flags & 0x04) != 0;

        for (int y = 0; y < TileSize; y++)
        {
            int srcY = vFlip ? (TileSize - 1 - y) : y;
            byte row = src[srcY];

            if (hFlip)  row = ReverseBits(row);
            if (invert) row = (byte)~row;

            dst[y] = row;
        }
    }

    static byte[] CanonicalizeTile(byte[] tile)
    {
        byte[] best = null;

        for (byte flags = 0; flags < 8; flags++)
        {
            TransformTile(tile, flags, TransformScratch);

            if (best == null || CompareTiles(TransformScratch, best) < 0)
                best = (byte[])TransformScratch.Clone();
        }

        return best;
    }

    static int CompareTiles(byte[] a, byte[] b)
    {
        for (int i = 0; i < TileSize; i++)
        {
            int diff = a[i] - b[i];
            if (diff != 0) return diff;
        }

        return 0;
    }


    static byte[][] BuildDictionary(List<byte[]> tiles, int dictSize, int iterations)
    {
        Random rand = new(1234);

        byte[][] centroids = new byte[dictSize][];
        for (int i = 0; i < dictSize; i++)
            centroids[i] = (byte[])tiles[rand.Next(tiles.Count)].Clone();

        int[] assignments = new int[tiles.Count];

        for (int it = 0; it < iterations; it++)
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                int bestIndex = 0;
                int bestDist = int.MaxValue;

                for (int k = 0; k < dictSize; k++)
                {
                    int d = HammingDistance(tiles[i], centroids[k]);
                    if (d < bestDist)
                    {
                        bestDist  = d;
                        bestIndex = k;
                    }
                }

                assignments[i] = bestIndex;
            }

            int[][] counts = new int[dictSize][];
            int[]   totals = new int[dictSize];

            for (int k = 0; k < dictSize; k++)
                counts[k] = new int[TileSize * 8];

            for (int i = 0; i < tiles.Count; i++)
            {
                int k = assignments[i];
                totals[k]++;

                byte[] tile = tiles[i];

                for (int row = 0; row < TileSize; row++)
                {
                    byte rowBits = tile[row];

                    for (int bit = 0; bit < 8; bit++)
                    {
                        int bitVal = (rowBits >> bit) & 1;
                        counts[k][row * 8 + bit] += bitVal;
                    }
                }
            }

            for (int k = 0; k < dictSize; k++)
            {
                if (totals[k] == 0) continue;

                byte[] newCentroid = new byte[TileSize];

                for (int row = 0; row < TileSize; row++)
                {
                    byte rowBits = 0;

                    for (int bit = 0; bit < 8; bit++)
                    {
                        int idx     = row * 8 + bit;
                        int ones    = counts[k][idx];
                        int bitVal  = ones >= (totals[k] - ones) ? 1 : 0;
                        rowBits    |= (byte)(bitVal << bit);
                    }

                    newCentroid[row] = rowBits;
                }

                centroids[k] = newCentroid;
            }
        }

        return centroids;
    }


    static int HammingDistance(byte[] a, byte[] b)
    {
        int dist = 0;

        if ((TileSize & 7) == 0)
        {
            for (int i = 0; i < TileSize; i += 8)
            {
                ulong x  = Unsafe.ReadUnaligned<ulong>(ref a[i >> 3]);
                ulong y  = Unsafe.ReadUnaligned<ulong>(ref b[i >> 3]);
                dist    += BitOperations.PopCount(x ^ y);
            }
        }
        else
        {
            for (int i = 0; i < TileSize; i++)
                dist += BitOperations.PopCount((uint)(a[i] ^ b[i]));
        }

        return dist;
    }

    static int FindBestMatchDistance(byte[][] dict, byte[] tile, out int bestIndex, out byte bestFlags)
    {
        int bestDist = int.MaxValue;
        bestIndex    = 0;
        bestFlags    = 0;

        for (int i = 0; i < dict.Length; i++)
        {
            for (byte flags = 0; flags < 8; flags++)
            {
                TransformTile(dict[i], flags, TransformScratch);
                int d = HammingDistance(tile, TransformScratch);
                if (d < bestDist)
                {
                    bestDist  = d;
                    bestIndex = i;
                    bestFlags = flags;
                }
            }
        }

        return bestDist;
    }


    static void WriteHeader(BinaryWriter bw, int frameCount)
    {
        bw.Write([(byte)'P', (byte)'K', (byte)'V', (byte)'D']);
        bw.Write((ushort)Width);
        bw.Write((ushort)Height);
        bw.Write((byte)TileSize);
        bw.Write((ushort)Dict1Size);
        bw.Write((ushort)Dict2Size);
        bw.Write(frameCount);
    }


    static byte[][] InitTilePool()
    {
        var arr = new byte[TilesPerFrame][];
        for (int i = 0; i < TilesPerFrame; i++)
            arr[i] = new byte[TileSize];

        return arr;
    }

    static byte ReverseBits(byte b)
    {
        b = (byte)(((b & 0xF0) >> 4) | ((b & 0x0F) << 4));
        b = (byte)(((b & 0xCC) >> 2) | ((b & 0x33) << 2));
        b = (byte)(((b & 0xAA) >> 1) | ((b & 0x55) << 1));
        return b;
    }
}