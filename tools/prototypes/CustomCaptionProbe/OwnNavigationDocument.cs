using System;
using System.Text;

namespace CustomCaptionProbe
{
    internal sealed class OwnNavigationDocument
    {
        internal const string Content = "<!doctype html><meta charset='utf-8'><style>html,body{background:transparent;margin:0;color:white}p{margin:30px;font:18px monospace}b{display:inline-block;width:18px;height:18px;background:#fff;border:2px solid #000}</style><p id='label'></p><b></b>";
        private const string Prefix = "data:text/html;charset=utf-8;base64,";
        private readonly string expected;
        internal string Html { get; }
        internal OwnNavigationDocument()
        {
            Html = Content + "<!--agshell-own-document:" + Guid.NewGuid().ToString("N") + " -->";
            expected = Prefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(Html));
        }
        internal bool Matches(string? uri) => uri != null && uri.Length == expected.Length &&
            string.Equals(uri, expected, StringComparison.Ordinal);
    }
}
