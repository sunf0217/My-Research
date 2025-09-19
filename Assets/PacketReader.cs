// PacketReader.cs (完全版)
using System.Collections.Generic;

public class PacketReader
{
    private List<int> data;
    private int position;

    public PacketReader(List<int> packetData)
    {
        data = packetData;
        position = 1; // messageTypeは既に読んだので1からスタート
    }

    public bool HasNext()
    {
        return position < data.Count;
    }

    // 1バイト読み込む
    public int GetByte()
    {
        if (HasNext()) return data[position++];
        return 0;
    }

    // ★★★ 可変長整数を正しく読み込むための最重要関数 ★★★
    public int GetUint()
    {
        int n = GetByte();
        if ((n & 0x80) != 0)
        {
            n += (GetByte() << 7) - 0x80;
            if ((n & (1 << 13)) != 0)
            {
                n += (GetByte() << 13) - (1 << 13);
                if ((n & (1 << 20)) != 0)
                {
                    n += (GetByte() << 20) - (1 << 20);
                }
            }
        }
        return n;
    }
}