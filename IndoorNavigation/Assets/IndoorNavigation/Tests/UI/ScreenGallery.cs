using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using UnityEngine;

namespace IndoorNavigation.Tests.UI
{
    /// <summary>Collects Unity captures in flow order and publishes a local browser gallery.</summary>
    internal sealed class ScreenGallery
    {
        private readonly string output;
        private readonly Dictionary<string, List<Shot>> screens = new Dictionary<string, List<Shot>>();
        private readonly List<string> order = new List<string>();

        private readonly struct Shot
        {
            public readonly Vector2Int Size;
            public readonly byte[] Png;

            public Shot(Vector2Int size, byte[] png)
            {
                Size = size;
                Png = png;
            }
        }

        public ScreenGallery(string output) => this.output = output;

        public void Begin()
        {
            order.Clear();
            screens.Clear();
        }

        public void Add(string name, Vector2Int size, byte[] png)
        {
            if (!screens.TryGetValue(name, out var shots))
            {
                shots = new List<Shot>();
                screens.Add(name, shots);
                order.Add(name);
            }

            shots.Add(new Shot(size, png));
        }

        public void Publish()
        {
            Directory.CreateDirectory(output);
            var html = new StringBuilder(@"<!doctype html>
<html lang=""en"">
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1"">
<title>Indoor Navigation screen gallery</title>
<style>
body { background:#eef0f2; color:#14171f; font:16px/1.5 system-ui,sans-serif; margin:0 auto; max-width:1100px; padding:24px; }
h1,h2 { line-height:1.15; }
a { color:#0c615b; }
nav { display:flex; flex-wrap:wrap; gap:8px; margin:20px 0 32px; }
nav a { background:white; padding:5px 12px; border-radius:20px; }
section { background:white; border-radius:20px; padding:18px 22px; margin-bottom:16px; }
.shots { display:flex; flex-wrap:wrap; gap:16px; align-items:flex-start; }
figure { width:min(240px,100%); margin:0; }
figcaption { margin-top:5px; font-size:14px; color:#404857; }
img { display:block; width:100%; height:auto; border:1px solid #d5dadf; border-radius:14px; }
</style>
<main>
<h1 id=""top"">Indoor Navigation screen gallery</h1>
<p>Rendered in the Unity Editor. Select an image to open it at full size.
Position and phone tilt use simulated data. Camera imagery and iOS system UI require a device.</p>");
            html.Append("<p>").Append(order.Count).Append(" screen states · Captured ")
                .Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm zzz", System.Globalization.CultureInfo.InvariantCulture))
                .AppendLine("</p><nav aria-label=\"Jump to screen\">");

            foreach (string name in order)
                html.Append("<a href=\"#").Append(name).Append("\">").Append(Title(name)).AppendLine("</a>");
            html.AppendLine("</nav>");

            foreach (string name in order)
            {
                string title = Title(name);
                html.Append("<section id=\"").Append(name).Append("\"><h2>").Append(title).AppendLine("</h2><div class=\"shots\">");
                foreach (Shot shot in screens[name])
                {
                    string filename = name + "-" + shot.Size.x + ".png";
                    File.WriteAllBytes(Path.Combine(output, filename), shot.Png);
                    string caption = $"{shot.Size.x} × {shot.Size.y} · {(shot.Size.x == 402 ? "IKDC" : "Sample building")}";
                    html.Append("<figure><a href=\"").Append(filename).Append("\"><img loading=\"lazy\" src=\"")
                        .Append(filename).Append("\" width=\"").Append(shot.Size.x).Append("\" height=\"")
                        .Append(shot.Size.y).Append("\" alt=\"").Append(title).Append(", ").Append(caption)
                        .Append("\"></a><figcaption>").Append(caption).AppendLine("</figcaption></figure>");
                }

                html.AppendLine("</div><p><a href=\"#top\">Back to screens</a></p></section>");
            }

            html.AppendLine("</main></html>");
            File.WriteAllText(Path.Combine(output, "index.html"), html.ToString());
        }

        private static string Title(string name) =>
            WebUtility.HtmlEncode(System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Replace('-', ' ')));
    }
}
