using LuyenThi.Domain;
using LuyenThi.Infrastructure;

namespace LuyenThi.Tests;

public sealed class DemoQuestionGeneratorTests
{
    [Fact]
    public async Task MathBranch_GeneratesDistinctReducedOptions()
    {
        var generator = new DemoQuestionGenerator();
        var bank = new QuestionBank { Name = "Toán 6", Topic = "Toán" };

        var questions = await generator.GenerateAsync(bank, 10, TestContext.Current.CancellationToken);

        Assert.Equal(10, questions.Count);
        foreach (var q in questions)
        {
            Assert.Equal(4, q.Options.Count);
            Assert.Equal(4, q.Options.Distinct(StringComparer.Ordinal).Count());
            Assert.InRange(q.CorrectOptionIndex, 0, 3);
        }
    }
}
