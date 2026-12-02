using LuyenThi.Application;

namespace LuyenThi.Tests;

public sealed class CsvQuestionsTests
{
    [Fact]
    public void Parse_HandlesQuotedCommasAndCrLf()
    {
        var csv = "Prompt,OptionA,OptionB,OptionC,OptionD,CorrectIndex,Explanation\r\n" +
                  "\"Tính $1,5 + 2,5$\",\"3\",\"4\",\"5\",\"6\",1,\"Cộng hai số thập phân, kết quả là 4\"\r\n\r\n" +
                  "Thủ đô Việt Nam?,Hà Nội,Đà Nẵng,Huế,TP.HCM,0,\r\n";

        var questions = CsvQuestions.Parse(csv);

        Assert.Equal(2, questions.Count);
        Assert.Equal("Tính $1,5 + 2,5$", questions[0].Prompt);
        Assert.Equal(4, questions[0].Options.Count);
        Assert.Equal(1, questions[0].CorrectOptionIndex);
        Assert.Equal("Cộng hai số thập phân, kết quả là 4", questions[0].Explanation);
        Assert.Equal("Thủ đô Việt Nam?", questions[1].Prompt);
        Assert.Equal(0, questions[1].CorrectOptionIndex);
    }

    [Fact]
    public void Parse_SkipsInvalidRowsAndEmptyInput()
    {
        Assert.Empty(CsvQuestions.Parse(""));
        var csv = "Prompt,OptionA,OptionB,CorrectIndex\nCâu thiếu đáp án,A,B,abc\n";
        Assert.Empty(CsvQuestions.Parse(csv));
    }
}
