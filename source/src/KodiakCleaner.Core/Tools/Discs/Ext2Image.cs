using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>
/// Writes an empty ext2 file system into a file: the persistence file a Linux live USB keeps its changes in (Ubuntu's
/// casper-rw, Debian live's persistence). Windows can't make ext2 itself. 4 KB blocks, 32768 blocks and 2048 inodes per group, a copy
/// of the superblock and group table in every group, no optional features (every Linux reads it). The root holds lost+found and,
/// when given, one small text file (Debian's persistence.conf). Only metadata is written; the rest of the file stays zeros.
/// </summary>
public static class Ext2Image
{
    private const int Block = 4096, BlocksPerGroup = 32768, InodesPerGroup = 2048, InodeSize = 128;
    private const int InodeTableBlocks = InodesPerGroup * InodeSize / Block; // 64
    private const int RootInode = 2, LostFoundInode = 11, FileInode = 12;

    /// <summary>The smallest and largest sizes offered (a FAT32 file can't reach 4 GB).</summary>
    public const long MinBytes = 16L << 20, MaxBytes = 4095L << 20;

    public static void Write(string path, long bytes, string label, string? fileName = null, string? fileText = null)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        Write(fs, bytes, label, fileName, fileText);
    }

    public static void Write(Stream output, long bytes, string label, string? fileName = null, string? fileText = null)
    {
        if (bytes < MinBytes || bytes > MaxBytes) throw new ArgumentOutOfRangeException(nameof(bytes), "Persistence must be 16 MB to 4095 MB.");
        long blocks = bytes / Block;
        int groups = (int)((blocks + BlocksPerGroup - 1) / BlocksPerGroup);
        int gdtBlocks = (groups * 32 + Block - 1) / Block;
        int meta = 1 + gdtBlocks + 2 + InodeTableBlocks; // superblock, group table, two bitmaps, inode table
        // A last group too small to hold its own metadata is dropped.
        long lastSize = blocks - (long)(groups - 1) * BlocksPerGroup;
        if (groups > 1 && lastSize < meta + 64) { groups--; blocks = (long)groups * BlocksPerGroup; }
        output.SetLength(blocks * Block);

        bool withFile = fileName is not null && fileText is not null;
        int dataBlocks = withFile ? 3 : 2; // root, lost+found, the file
        long firstData = meta; // in group 0, right after its metadata
        long rootBlock = firstData, lostBlock = firstData + 1, fileBlock = firstData + 2;
        uint now = (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        int usedInodes = withFile ? FileInode : LostFoundInode; // 1-10 reserved, 11 lost+found, 12 the file
        long freeBlocksTotal = 0;
        var gdt = new byte[gdtBlocks * Block];
        var groupFree = new int[groups];
        for (int g = 0; g < groups; g++)
        {
            long start = (long)g * BlocksPerGroup;
            int size = (int)Math.Min(BlocksPerGroup, blocks - start);
            int used = meta + (g == 0 ? dataBlocks : 0);
            groupFree[g] = size - used;
            freeBlocksTotal += groupFree[g];
            var entry = gdt.AsSpan(g * 32, 32);
            BinaryPrimitives.WriteUInt32LittleEndian(entry, (uint)(start + 1 + gdtBlocks));          // block bitmap
            BinaryPrimitives.WriteUInt32LittleEndian(entry[4..], (uint)(start + 2 + gdtBlocks));     // inode bitmap
            BinaryPrimitives.WriteUInt32LittleEndian(entry[8..], (uint)(start + 3 + gdtBlocks));     // inode table
            BinaryPrimitives.WriteUInt16LittleEndian(entry[12..], (ushort)groupFree[g]);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[14..], (ushort)(InodesPerGroup - (g == 0 ? usedInodes : 0)));
            BinaryPrimitives.WriteUInt16LittleEndian(entry[16..], (ushort)(g == 0 ? 2 : 0));        // directories: root, lost+found
        }

        var uuid = RandomNumberGenerator.GetBytes(16);
        uuid[6] = (byte)((uuid[6] & 0x0F) | 0x40); uuid[8] = (byte)((uuid[8] & 0x3F) | 0x80);
        for (int g = 0; g < groups; g++)
        {
            long start = (long)g * BlocksPerGroup;
            int size = (int)Math.Min(BlocksPerGroup, blocks - start);
            var sb = Superblock(blocks, groups, freeBlocksTotal, (long)groups * InodesPerGroup - usedInodes, g, now, uuid, label);
            if (g == 0) WriteAt(output, 1024, sb);
            else WriteAt(output, start * Block, sb);
            WriteAt(output, (start + 1) * Block, gdt);

            var blockBitmap = new byte[Block];
            int used = meta + (g == 0 ? dataBlocks : 0);
            for (int b = 0; b < used; b++) SetBit(blockBitmap, b);
            for (int b = size; b < BlocksPerGroup; b++) SetBit(blockBitmap, b); // past the end of a short last group
            WriteAt(output, (start + 1 + gdtBlocks) * Block, blockBitmap);

            var inodeBitmap = new byte[Block];
            if (g == 0) for (int i = 0; i < usedInodes; i++) SetBit(inodeBitmap, i);
            for (int i = InodesPerGroup; i < Block * 8; i++) SetBit(inodeBitmap, i);
            WriteAt(output, (start + 2 + gdtBlocks) * Block, inodeBitmap);
        }

        // Group 0's inode table: root, lost+found and the file.
        long table = (3 + gdtBlocks) * (long)Block;
        WriteAt(output, table + (RootInode - 1) * InodeSize, Inode(0x41ED, Block, 3, rootBlock, now));        // drwxr-xr-x
        WriteAt(output, table + (LostFoundInode - 1) * InodeSize, Inode(0x41C0, Block, 2, lostBlock, now));  // drwx------
        var root = new DirBlock();
        root.Add(RootInode, "."); root.Add(RootInode, ".."); root.Add(LostFoundInode, "lost+found");
        if (withFile)
        {
            var text = Encoding.UTF8.GetBytes(fileText!);
            if (text.Length > Block) throw new ArgumentException("The file must fit in one block.", nameof(fileText));
            WriteAt(output, table + (FileInode - 1) * InodeSize, Inode(0x81A4, text.Length, 1, fileBlock, now)); // -rw-r--r--
            root.Add(FileInode, fileName!);
            var data = new byte[Block];
            text.CopyTo(data, 0);
            WriteAt(output, fileBlock * Block, data);
        }
        WriteAt(output, rootBlock * Block, root.Finish());
        var lost = new DirBlock();
        lost.Add(LostFoundInode, "."); lost.Add(RootInode, "..");
        WriteAt(output, lostBlock * Block, lost.Finish());
        output.Flush();
    }

    private static byte[] Superblock(long blocks, int groups, long freeBlocks, long freeInodes, int group, uint now, byte[] uuid, string label)
    {
        var sb = new byte[1024];
        var s = sb.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(s, (uint)(groups * InodesPerGroup));   // inodes
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], (uint)blocks);
        BinaryPrimitives.WriteUInt32LittleEndian(s[12..], (uint)freeBlocks);
        BinaryPrimitives.WriteUInt32LittleEndian(s[16..], (uint)freeInodes);
        BinaryPrimitives.WriteUInt32LittleEndian(s[20..], 0);                            // first data block (4 KB blocks)
        BinaryPrimitives.WriteUInt32LittleEndian(s[24..], 2);                            // log2(block size / 1024)
        BinaryPrimitives.WriteUInt32LittleEndian(s[28..], 2);
        BinaryPrimitives.WriteUInt32LittleEndian(s[32..], BlocksPerGroup);
        BinaryPrimitives.WriteUInt32LittleEndian(s[36..], BlocksPerGroup);
        BinaryPrimitives.WriteUInt32LittleEndian(s[40..], InodesPerGroup);
        BinaryPrimitives.WriteUInt32LittleEndian(s[48..], now);                          // written
        BinaryPrimitives.WriteUInt16LittleEndian(s[54..], 0xFFFF);                       // no forced check by mount count
        BinaryPrimitives.WriteUInt16LittleEndian(s[56..], 0xEF53);                       // magic
        BinaryPrimitives.WriteUInt16LittleEndian(s[58..], 1);                            // clean
        BinaryPrimitives.WriteUInt16LittleEndian(s[60..], 1);                            // on errors: continue
        BinaryPrimitives.WriteUInt32LittleEndian(s[64..], now);                          // last checked
        BinaryPrimitives.WriteUInt32LittleEndian(s[76..], 1);                            // revision 1
        BinaryPrimitives.WriteUInt32LittleEndian(s[84..], LostFoundInode);               // first normal inode
        BinaryPrimitives.WriteUInt16LittleEndian(s[88..], InodeSize);
        BinaryPrimitives.WriteUInt16LittleEndian(s[90..], (ushort)group);
        uuid.CopyTo(s[104..]);
        var name = Encoding.ASCII.GetBytes(label.Length > 16 ? label[..16] : label);
        name.CopyTo(s[120..]);
        return sb;
    }

    private static byte[] Inode(ushort mode, int size, ushort links, long block, uint now)
    {
        var inode = new byte[InodeSize];
        var s = inode.AsSpan();
        BinaryPrimitives.WriteUInt16LittleEndian(s, mode);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], (uint)size);
        BinaryPrimitives.WriteUInt32LittleEndian(s[8..], now);
        BinaryPrimitives.WriteUInt32LittleEndian(s[12..], now);
        BinaryPrimitives.WriteUInt32LittleEndian(s[16..], now);
        BinaryPrimitives.WriteUInt16LittleEndian(s[26..], links);
        BinaryPrimitives.WriteUInt32LittleEndian(s[28..], Block / 512);                // 512-byte units held
        BinaryPrimitives.WriteUInt32LittleEndian(s[40..], (uint)block);                // i_block[0]
        return inode;
    }

    private static void SetBit(byte[] map, int bit) => map[bit >> 3] |= (byte)(1 << (bit & 7));

    private static void WriteAt(Stream s, long offset, byte[] data)
    {
        s.Position = offset;
        s.Write(data, 0, data.Length);
    }

    /// <summary>A directory block: entries of inode, record length, name length (16-bit, no file type) and name, the last one filling the block.</summary>
    private sealed class DirBlock
    {
        private readonly byte[] _data = new byte[Block];
        private int _at, _last = -1;

        public void Add(int inode, string name)
        {
            var bytes = Encoding.UTF8.GetBytes(name);
            int len = (8 + bytes.Length + 3) & ~3;
            BinaryPrimitives.WriteUInt32LittleEndian(_data.AsSpan(_at), (uint)inode);
            BinaryPrimitives.WriteUInt16LittleEndian(_data.AsSpan(_at + 4), (ushort)len);
            BinaryPrimitives.WriteUInt16LittleEndian(_data.AsSpan(_at + 6), (ushort)bytes.Length);
            bytes.CopyTo(_data, _at + 8);
            _last = _at;
            _at += len;
        }

        public byte[] Finish()
        {
            BinaryPrimitives.WriteUInt16LittleEndian(_data.AsSpan(_last + 4), (ushort)(Block - _last));
            return _data;
        }
    }
}
