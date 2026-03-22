using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Sauerbraten (Cube 2)のネットワークプロトコルで使用される
/// 特殊な圧縮形式をデコードするためのリーダー
/// </summary>
public class Cube2BinaryReader : IDisposable
{
    private readonly MemoryStream _stream;
    private readonly BinaryReader _reader;
    private const float COMPRESSED_COORD_FACTOR = 8.0f; // stream.cppに基づき確定

    public Cube2BinaryReader(byte[] data)
    {
        _stream = new MemoryStream(data);
        _reader = new BinaryReader(_stream);
    }

    // IDisposable の実装
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_reader != null)
            {
                _reader.Close();
            }
        }
    }

    // ----------------------------------------------------
    // 1. 基本的な読み取り関数 (安定化済み)
    // ----------------------------------------------------

    public bool CanRead()
    {
        return _stream.Position < _stream.Length;
    }

    public byte GetByte()
    {
        if (!CanRead()) throw new EndOfStreamException("End of stream reached.");
        return _reader.ReadByte();
    }

    /// <summary>
    /// 可変長整数 (Uint) - 内部を uint に変更し、オーバーフローを防止
    /// </summary>
    public int GetUint()
    {
        uint i = 0; // 符号なし整数で中間結果を保持
        int nextByte;
        int shift = 0;

        do
        {
            if (!CanRead()) throw new EndOfStreamException("End of stream while reading uint.");
            nextByte = _reader.ReadByte();

            // 符号なし整数でシフト演算
            i |= (uint)(nextByte & 0x7F) << shift;
            shift += 7;
        }
        while (nextByte >= 0x80);

        return (int)i; // 最終的な戻り値は int にキャスト
    }

    /// <summary>
    /// int (符号付き可変長整数)
    /// </summary>
    public int GetInt()
    {
        uint i = (uint)GetUint();
        // ZigZag Encodingのデコード
        return (int)(i >> 1) ^ (-(int)(i & 1));
    }

    public void SkipString()
    {
        while (CanRead())
        {
            if (_reader.ReadByte() == 0) break;
        }
    }

    // ----------------------------------------------------
    // 2. プレイヤー位置・角度の読み取り関数
    // ----------------------------------------------------

    public float GetCompressed()
    {
        int compressedInt = GetInt();
        return (float)compressedInt / COMPRESSED_COORD_FACTOR;
    }

    /// <summary>
    /// ヨー角とピッチ角をデコード。N_POSの構造に合わせ GetUint を連続で使用
    /// </summary>
    public (float yaw, float pitch) GetOrient()
    {
        // 角度はVarIntとして読み取り、0-255に圧縮されていると仮定
        uint yawVal = (uint)GetUint();
        uint pitchVal = (uint)GetUint();

        float yaw = (yawVal / 255.0f) * 360.0f;
        float pitch = (pitchVal / 255.0f) * 360.0f;

        return (yaw, pitch);
    }

    public void SkipCompressed(int count)
    {
        for (int i = 0; i < count; i++)
        {
            GetCompressed();
        }
    }
}