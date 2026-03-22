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
    public int GetSauerInt()
    {
        // 1バイト目を読み込み、符号付き8ビット(sbyte)として解釈する
        int c = (int)(sbyte)(byte)GetByte();

        // --- ケース1: 3バイト形式 (128 [低位] [高位]) ---
        // 10進数の128は、sbyte(符号付き)では -128 として扱われる
        if (c == -128)
        {
            int n = GetByte();       // 2バイト目
            n |= GetByte() << 8;     // 3バイト目

            // 16bit符号付き整数としての符号拡張 (負の数対応)
            if ((n & 0x8000) != 0) n |= ~0xFFFF;
            return n;
        }
        // --- ケース2: 5バイト形式 (129 [b1] [b2] [b3] [b4]) ---
        // 10進数の129は、sbyte(符号付き)では -127 として扱われる
        else if (c == -127)
        {
            int n = GetByte();
            n |= GetByte() << 8;
            n |= GetByte() << 16;
            n |= GetByte() << 24;
            return n;
        }

        // --- ケース3: 1バイト形式 (-126 ～ 127) ---
        // フラグ以外の数値はそのまま返す
        return c;
    }
}