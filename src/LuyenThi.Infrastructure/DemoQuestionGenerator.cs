using LuyenThi.Application;
using LuyenThi.Domain;

namespace LuyenThi.Infrastructure;

public sealed class DemoQuestionGenerator : IQuestionGenerator
{
    public Task<IReadOnlyList<Question>> GenerateAsync(QuestionBank bank, int count, CancellationToken cancellationToken = default)
    {
        var result = new List<Question>();
        if (bank.Topic.Contains("toán", StringComparison.OrdinalIgnoreCase) || bank.Name.Contains("toán", StringComparison.OrdinalIgnoreCase))
        {
            for (var i = 0; i < count; i++)
            {
                var denominator = Random.Shared.Next(3, 10);
                var a = Random.Shared.Next(1, denominator);
                var b = Random.Shared.Next(1, denominator);
                var correct = a + b;
                var options = new[] { $"{correct}/{denominator}", $"{correct + 1}/{denominator}", $"{correct - 1}/{denominator}", $"{correct + 2}/{denominator}" };
                var answer = Random.Shared.Next(options.Length);
                (options[0], options[answer]) = (options[answer], options[0]);
                result.Add(new Question
                {
                    Prompt = $"[Gợi ý minh họa] Tính $\\frac{{{a}}}{{{denominator}}} + \\frac{{{b}}}{{{denominator}}}$.",
                    Options = [.. options], CorrectOptionIndex = answer,
                    Explanation = $"Cộng hai tử số: {a} + {b} = {correct}, giữ nguyên mẫu số {denominator}."
                });
            }
        }
        else
        {
            for (var i = 0; i < count; i++)
            {
                var source = bank.Questions.Count == 0 ? null : bank.Questions[Random.Shared.Next(bank.Questions.Count)];
                result.Add(new Question
                {
                    Prompt = source is null ? $"[Bản nháp mẫu · {bank.Topic}] Hãy bổ sung nội dung câu hỏi tương tự cho chủ đề này." : $"[Bản nháp mẫu · {bank.Topic}] Câu tham khảo để tạo câu tương tự: {source.Prompt}",
                    Options = source is null ? ["Phương án A", "Phương án B", "Phương án C", "Phương án D"] : [.. source.Options],
                    CorrectOptionIndex = source?.CorrectOptionIndex ?? 0,
                    Explanation = source?.Explanation ?? "Bản nháp mẫu cần được biên tập trước khi sử dụng."
                });
            }
        }
        return Task.FromResult<IReadOnlyList<Question>>(result);
    }
}
