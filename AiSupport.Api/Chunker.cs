using System.Text;

namespace AiSupport.Api;

public static class Chunker
{
    // Для учебного примера 300; в реальных документах обычно 800–1000
    public static List<string> Split(string text, int maxChars = 220)
    {
        var chunks = new List<string>();
        var current = new StringBuilder();

        var paragraphs = text.Split(new[] { "\r\n\r\n", "\n\n" },
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var paragraph in paragraphs)
        {
            // абзац длиннее лимита режем жёстко
            string[] parts = paragraph.Length <= maxChars
                ? [paragraph]
                : Enumerable.Range(0, (paragraph.Length + maxChars - 1) / maxChars)
                    .Select(i => paragraph.Substring(i * maxChars,
                        Math.Min(maxChars, paragraph.Length - i * maxChars)))
                    .ToArray();

            foreach (var part in parts)
            {
                if (current.Length > 0 && current.Length + part.Length + 2 > maxChars)
                {
                    chunks.Add(current.ToString());
                    current.Clear();
                }
                if (current.Length > 0) current.Append("\n\n");
                current.Append(part);
            }
        }

        if (current.Length > 0) chunks.Add(current.ToString());
        return chunks;
    }
}