// ReplayFrame.cs
using System.Collections.Generic;

public class ReplayFrame
{
    public int GameMillis;      // ゲーム内時間
    public int Channel;         // チャンネル
    public List<int> DataBytes; // データ本体（バイト列）
}
