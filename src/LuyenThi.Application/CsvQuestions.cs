using LuyenThi.Domain;

namespace LuyenThi.Application;

internal static class CsvQuestions
{
    public static List<Question> Parse(string csv)
    {
        var rows = ParseRows(csv);
        if (rows.Count == 0) return [];
        var header = rows[0].Select(x => x.Trim()).ToList();
        int Col(string name, int fallback = -1) => header.FindIndex(h => h.Equals(name, StringComparison.OrdinalIgnoreCase)) is var i && i >= 0 ? i : fallback;
        var promptCol = Col("Prompt", 0);
        var optionCols = new[] { Col("OptionA", 1), Col("OptionB", 2), Col("OptionC", 3), Col("OptionD", 4) };
        var correctCol = Col("CorrectIndex", 5);
        var explanationCol = Col("Explanation", 6);
        var result = new List<Question>();
        foreach (var row in rows.Skip(1))
        {
            if (row.All(string.IsNullOrWhiteSpace)) continue;
            var options = optionCols.Where(i => i >= 0 && i < row.Count).Select(i => row[i].Trim()).Where(x => x.Length > 0).ToList();
            if (promptCol >= row.Count || correctCol >= row.Count || !int.TryParse(row[correctCol], out var answer)) continue;
            var question = new Question { Prompt = row[promptCol].Trim(), Options = options, CorrectOptionIndex = answer };
            if (explanationCol >= 0 && explanationCol < row.Count) question.Explanation = row[explanationCol].Trim();
            result.Add(question);
        }
        return result;
    }

    private static List<List<string>> ParseRows(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"')
            {
                if (quoted && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (c == ',' && !quoted) { row.Add(field.ToString()); field.Clear(); }
            else if ((c == '\r' || c == '\n') && !quoted)
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear(); rows.Add(row); row = [];
            }
            else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }
}
