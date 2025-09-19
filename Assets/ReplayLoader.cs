// ReplayLoader.cs
using UnityEngine;
using System.Collections.Generic;
using System.Linq;

public class ReplayLoader
{
    public static List<ReplayFrame> LoadReplayData(string resourcePath)
    {
        var frameList = new List<ReplayFrame>();
        TextAsset csvFile = Resources.Load<TextAsset>(resourcePath);

        if (csvFile == null)
        {
            Debug.LogError("CSV file not found at: " + resourcePath);
            return frameList;
        }

        var lines = csvFile.text.Split('\n');

        // ヘッダー行をスキップ
        for (int i = 1; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (string.IsNullOrEmpty(line)) continue;

            var parts = line.Split(',');

            var frame = new ReplayFrame();
            frame.GameMillis = int.Parse(parts[0]);
            frame.Channel = int.Parse(parts[1]);

            frame.DataBytes = new List<int>();
            var byteStrings = parts[3].Trim().Split(' ');
            foreach (var s in byteStrings)
            {
                if (!string.IsNullOrEmpty(s))
                {
                    frame.DataBytes.Add(int.Parse(s));
                }
            }

            frameList.Add(frame);
        }
        return frameList;
    }
}
