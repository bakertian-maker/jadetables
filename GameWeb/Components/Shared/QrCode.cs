using System.Text;
using QRCoder;

namespace GameWeb.Components.Shared;

/// <summary>Draws a link as a QR code. Made on our own server, so no other website learns about the room.</summary>
public static class QrCode
{
    /// <summary>The dark squares as one SVG path, in a picture of Size by Size squares with the white edge scanners need.</summary>
    public static (int Size, string Path) Draw(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var rows = data.ModuleMatrix;
        var path = new StringBuilder();
        for (int y = 0; y < rows.Count; y++)
            for (int x = 0; x < rows.Count; x++)
            {
                if (!rows[y][x]) continue;
                int from = x;
                while (x + 1 < rows.Count && rows[y][x + 1]) x++;
                path.Append($"M{from} {y}h{x - from + 1}v1H{from}z");
            }
        return (rows.Count, path.ToString());
    }
}
