using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AeroSpot.Core.Preview
{
    /// <summary>
    /// Lettore pure-C# read-only per file binari OLE2 Compound File Binary Format (CFBF: .ppt/.doc/.xls).
    /// Zero dipendenze esterne e zero processi COM Office.
    /// </summary>
    public sealed class Ole2CompoundFile : IDisposable
    {
        private static readonly byte[] Magic = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };
        private const uint EndOfChain = 0xFFFFFFFE;
        private const uint FreeSect = 0xFFFFFFFF;
        private const uint MaxValidSector = 0xFFFFFFFB;
        private const int MaxStreamBytesDefault = 64 * 1024 * 1024;

        private readonly FileStream _stream;
        private readonly int _sectorSize;
        private readonly int _miniSectorSize;
        private readonly uint _miniStreamCutoff;
        private readonly uint[] _fat;
        private readonly uint[] _miniFat;
        private readonly byte[] _miniStream;
        private readonly List<DirEntry> _entries;
        private bool _disposed;

        private sealed class DirEntry
        {
            public string Name { get; init; } = string.Empty;
            public byte ObjectType { get; init; }
            public uint StartSector { get; init; }
            public ulong Size { get; init; }
        }

        private Ole2CompoundFile(
            FileStream stream,
            int sectorSize,
            int miniSectorSize,
            uint miniStreamCutoff,
            uint[] fat,
            uint[] miniFat,
            byte[] miniStream,
            List<DirEntry> entries)
        {
            _stream = stream;
            _sectorSize = sectorSize;
            _miniSectorSize = miniSectorSize;
            _miniStreamCutoff = miniStreamCutoff;
            _fat = fat;
            _miniFat = miniFat;
            _miniStream = miniStream;
            _entries = entries;
        }

        public static Ole2CompoundFile? Open(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return null;

            FileStream? fs = null;
            try
            {
                fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (fs.Length < 512)
                {
                    fs.Dispose();
                    return null;
                }

                byte[] header = new byte[512];
                if (ReadExact(fs, header, 0, 512) != 512)
                {
                    fs.Dispose();
                    return null;
                }

                for (int i = 0; i < Magic.Length; i++)
                {
                    if (header[i] != Magic[i])
                    {
                        fs.Dispose();
                        return null;
                    }
                }

                ushort byteOrder = BitConverter.ToUInt16(header, 0x1C);
                if (byteOrder != 0xFFFE)
                {
                    fs.Dispose();
                    return null;
                }

                ushort sectorShift = BitConverter.ToUInt16(header, 0x1E);
                if (sectorShift != 9 && sectorShift != 12)
                {
                    fs.Dispose();
                    return null;
                }

                int sectorSize = 1 << sectorShift;
                ushort miniSectorShift = BitConverter.ToUInt16(header, 0x20);
                if (miniSectorShift < 4 || miniSectorShift > sectorShift)
                {
                    fs.Dispose();
                    return null;
                }

                int miniSectorSize = 1 << miniSectorShift;
                uint numFatSectors = BitConverter.ToUInt32(header, 0x2C);
                uint firstDirSector = BitConverter.ToUInt32(header, 0x30);
                uint miniStreamCutoff = BitConverter.ToUInt32(header, 0x38);
                if (miniStreamCutoff == 0) miniStreamCutoff = 4096;

                uint firstMiniFatSector = BitConverter.ToUInt32(header, 0x3C);
                uint numMiniFatSectors = BitConverter.ToUInt32(header, 0x40);
                uint firstDifatSector = BitConverter.ToUInt32(header, 0x44);
                uint numDifatSectors = BitConverter.ToUInt32(header, 0x48);

                long maxSectorsInFile = Math.Max(0, (fs.Length - sectorSize) / sectorSize + 1);
                if (numFatSectors == 0 || numFatSectors > maxSectorsInFile + 1024)
                {
                    fs.Dispose();
                    return null;
                }

                // 1. Raccolta settori FAT tramite DIFAT (109 inline + catena DIFAT)
                var fatSectorIds = new List<uint>((int)Math.Min(numFatSectors, 4096));
                for (int i = 0; i < 109 && fatSectorIds.Count < numFatSectors; i++)
                {
                    uint sid = BitConverter.ToUInt32(header, 0x4C + i * 4);
                    if (sid <= MaxValidSector) fatSectorIds.Add(sid);
                }

                uint difatSect = firstDifatSector;
                var visitedDifat = new HashSet<uint>();
                int intsPerSector = sectorSize / 4;
                byte[] sectorBuf = new byte[sectorSize];
                for (uint d = 0; d < numDifatSectors && difatSect <= MaxValidSector && fatSectorIds.Count < numFatSectors; d++)
                {
                    if (!visitedDifat.Add(difatSect)) break;
                    if (!TryReadSector(fs, difatSect, sectorSize, sectorBuf)) break;

                    for (int i = 0; i < intsPerSector - 1 && fatSectorIds.Count < numFatSectors; i++)
                    {
                        uint sid = BitConverter.ToUInt32(sectorBuf, i * 4);
                        if (sid <= MaxValidSector) fatSectorIds.Add(sid);
                    }
                    difatSect = BitConverter.ToUInt32(sectorBuf, (intsPerSector - 1) * 4);
                }

                if (fatSectorIds.Count == 0)
                {
                    fs.Dispose();
                    return null;
                }

                // 2. Costruzione tabella FAT
                uint[] fat = new uint[fatSectorIds.Count * intsPerSector];
                for (int s = 0; s < fatSectorIds.Count; s++)
                {
                    if (!TryReadSector(fs, fatSectorIds[s], sectorSize, sectorBuf))
                    {
                        for (int k = 0; k < intsPerSector; k++) fat[s * intsPerSector + k] = FreeSect;
                        continue;
                    }
                    Buffer.BlockCopy(sectorBuf, 0, fat, s * sectorSize, sectorSize);
                }

                // 3. Lettura Directory Entries
                byte[] dirBytes = ReadFatChain(fs, fat, firstDirSector, sectorSize, 16 * 1024 * 1024, null);
                if (dirBytes.Length < 128)
                {
                    fs.Dispose();
                    return null;
                }

                var entries = ParseDirectoryEntries(dirBytes, sectorShift == 9);
                if (entries.Count == 0)
                {
                    fs.Dispose();
                    return null;
                }

                // 4. MiniFAT e MiniStream (dalla Root Entry)
                uint[] miniFat = Array.Empty<uint>();
                if (numMiniFatSectors > 0 && firstMiniFatSector <= MaxValidSector)
                {
                    ulong capBytes = Math.Min((ulong)numMiniFatSectors * (ulong)sectorSize, 16UL * 1024 * 1024);
                    byte[] miniFatBytes = ReadFatChain(fs, fat, firstMiniFatSector, sectorSize, (int)capBytes, (int)capBytes);
                    int count = miniFatBytes.Length / 4;
                    miniFat = new uint[count];
                    Buffer.BlockCopy(miniFatBytes, 0, miniFat, 0, count * 4);
                }

                byte[] miniStream = Array.Empty<byte>();
                DirEntry? root = null;
                foreach (var entry in entries)
                {
                    if (entry.ObjectType == 5)
                    {
                        root = entry;
                        break;
                    }
                }

                if (root != null && root.StartSector <= MaxValidSector && root.Size > 0)
                {
                    int rootSize = (int)Math.Min(root.Size, (ulong)MaxStreamBytesDefault);
                    miniStream = ReadFatChain(fs, fat, root.StartSector, sectorSize, rootSize, rootSize);
                }

                return new Ole2CompoundFile(fs, sectorSize, miniSectorSize, miniStreamCutoff, fat, miniFat, miniStream, entries);
            }
            catch
            {
                fs?.Dispose();
                return null;
            }
        }

        public bool TryReadStream(string streamName, out byte[] data, int maxBytes = MaxStreamBytesDefault)
        {
            data = Array.Empty<byte>();
            if (_disposed || string.IsNullOrWhiteSpace(streamName)) return false;

            DirEntry? match = null;
            foreach (var entry in _entries)
            {
                if (entry.ObjectType == 2 && string.Equals(entry.Name, streamName, StringComparison.OrdinalIgnoreCase))
                {
                    match = entry;
                    break;
                }
            }

            if (match == null) return false;
            if (match.Size == 0)
            {
                data = Array.Empty<byte>();
                return true;
            }

            if (match.Size > (ulong)maxBytes) return false;
            int expectedSize = (int)match.Size;

            if (match.Size < _miniStreamCutoff)
            {
                data = ReadMiniChain(_miniStream, _miniFat, match.StartSector, _miniSectorSize, expectedSize);
                return data.Length > 0;
            }

            data = ReadFatChain(_stream, _fat, match.StartSector, _sectorSize, maxBytes, expectedSize);
            return data.Length > 0;
        }

        private static List<DirEntry> ParseDirectoryEntries(byte[] dirBytes, bool isVersion3)
        {
            var list = new List<DirEntry>(dirBytes.Length / 128);
            int entryCount = dirBytes.Length / 128;

            for (int i = 0; i < entryCount; i++)
            {
                int off = i * 128;
                byte objType = dirBytes[off + 0x42];
                if (objType != 1 && objType != 2 && objType != 5) continue;

                ushort nameByteLen = BitConverter.ToUInt16(dirBytes, off + 0x40);
                if (nameByteLen > 64) nameByteLen = 64;
                int strBytes = nameByteLen >= 2 ? nameByteLen - 2 : 0;
                string name = strBytes > 0 ? Encoding.Unicode.GetString(dirBytes, off, strBytes).TrimEnd('\0') : string.Empty;

                uint startSect = BitConverter.ToUInt32(dirBytes, off + 0x74);
                ulong size = isVersion3
                    ? BitConverter.ToUInt32(dirBytes, off + 0x78)
                    : BitConverter.ToUInt64(dirBytes, off + 0x78);

                list.Add(new DirEntry
                {
                    Name = name,
                    ObjectType = objType,
                    StartSector = startSect,
                    Size = size
                });
            }

            return list;
        }

        private static byte[] ReadFatChain(
            FileStream fs,
            uint[] fat,
            uint startSector,
            int sectorSize,
            int maxBytes,
            int? exactSize)
        {
            if (startSector > MaxValidSector || startSector >= fat.Length) return Array.Empty<byte>();

            int maxSectors = (maxBytes + sectorSize - 1) / sectorSize + 8;
            var visited = new HashSet<uint>();
            using var ms = exactSize.HasValue && exactSize.Value > 0
                ? new MemoryStream(Math.Min(exactSize.Value, maxBytes))
                : new MemoryStream();

            byte[] buf = new byte[sectorSize];
            uint cur = startSector;
            int totalRead = 0;

            for (int step = 0; step < maxSectors && cur <= MaxValidSector && cur < fat.Length; step++)
            {
                if (!visited.Add(cur)) break;
                if (!TryReadSector(fs, cur, sectorSize, buf)) break;

                int remaining = (exactSize.HasValue ? exactSize.Value : maxBytes) - totalRead;
                if (remaining <= 0) break;

                int toCopy = Math.Min(sectorSize, remaining);
                ms.Write(buf, 0, toCopy);
                totalRead += toCopy;

                if (exactSize.HasValue && totalRead >= exactSize.Value) break;
                if (totalRead >= maxBytes) break;

                uint next = fat[cur];
                if (next == EndOfChain || next > MaxValidSector) break;
                cur = next;
            }

            return ms.ToArray();
        }

        private static byte[] ReadMiniChain(
            byte[] miniStream,
            uint[] miniFat,
            uint startMiniSector,
            int miniSectorSize,
            int expectedSize)
        {
            if (miniStream.Length == 0 || miniFat.Length == 0 || expectedSize <= 0) return Array.Empty<byte>();
            if (startMiniSector > MaxValidSector || startMiniSector >= miniFat.Length) return Array.Empty<byte>();

            int maxSectors = (expectedSize + miniSectorSize - 1) / miniSectorSize + 8;
            var visited = new HashSet<uint>();
            byte[] result = new byte[expectedSize];
            uint cur = startMiniSector;
            int written = 0;

            for (int step = 0; step < maxSectors && cur <= MaxValidSector && cur < miniFat.Length; step++)
            {
                if (!visited.Add(cur)) break;
                long srcOff = (long)cur * miniSectorSize;
                if (srcOff < 0 || srcOff >= miniStream.Length) break;

                int avail = (int)Math.Min(miniSectorSize, miniStream.Length - srcOff);
                int toCopy = Math.Min(avail, expectedSize - written);
                if (toCopy <= 0) break;

                Buffer.BlockCopy(miniStream, (int)srcOff, result, written, toCopy);
                written += toCopy;

                if (written >= expectedSize) break;
                uint next = miniFat[cur];
                if (next == EndOfChain || next > MaxValidSector) break;
                cur = next;
            }

            if (written < expectedSize)
            {
                Array.Resize(ref result, written);
            }
            return result;
        }

        private static bool TryReadSector(FileStream fs, uint sectorIndex, int sectorSize, byte[] buffer)
        {
            long offset = ((long)sectorIndex + 1L) * sectorSize;
            if (offset < 0 || offset >= fs.Length) return false;
            fs.Position = offset;
            int read = ReadExact(fs, buffer, 0, sectorSize);
            if (read <= 0) return false;
            if (read < sectorSize) Array.Clear(buffer, read, sectorSize - read);
            return true;
        }

        private static int ReadExact(Stream s, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int n = s.Read(buffer, offset + total, count - total);
                if (n <= 0) break;
                total += n;
            }
            return total;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _stream.Dispose();
        }
    }
}
