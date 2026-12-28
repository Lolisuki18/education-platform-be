using System.Text;
using Application.Exceptions;
using Application.Features.Courses.Editing;
using Domain.CourseManagement.Enum;
using FluentAssertions;
using Xunit;

namespace UnitTests.Application.Features.Courses
{
    public class QuizCsvTests
    {
        private static List<ImportedQuiz> Parse(string csv) => QuizCsv.Parse(Encoding.UTF8.GetBytes(csv));

        [Theory]
        [InlineData(",")]
        [InlineData(";")]
        public void ReadsEveryType_WithEitherSeparator(string s)
        {
            var csv = "\uFEFF" + string.Join(s, "question", "type", "options", "answers", "note") + "\r\n"
                + string.Join(s, "\"Thủ đô, của Việt Nam?\"", "single", "Hà Nội|Huế", "hà nội", "dễ") + "\r\n"
                + string.Join(s, "Số chẵn?", "multiple", "1|2|4", "2|4", "") + "\r\n\r\n"
                + string.Join(s, "Trái đất tròn", "truefalse", "", "đúng", "") + "\r\n";

            var quizzes = Parse(csv);

            quizzes.Select(q => q.Type).Should().Equal(QuizType.SingleChoice, QuizType.MultipleChoice, QuizType.TrueFalse);
            quizzes[0].Question.Should().Be("Thủ đô, của Việt Nam?");
            quizzes[1].Answers.Should().Equal("2", "4");
            quizzes[2].TrueOrFalse.Should().BeTrue();
        }

        [Theory]
        [InlineData("Q,single,a|b,c", "Row 2")]
        [InlineData("Q,single,a|b,a|b", "exactly one")]
        [InlineData("Q,truefalse,,maybe", "true or false")]
        [InlineData("Q,essay,a|b,a", "type must be")]
        [InlineData(",single,a|b,a", "empty")]
        public void RefusesTheWholeFile_ForABadRow(string row, string reason)
        {
            var act = () => Parse("question,type,options,answers\n" + row);

            act.Should().Throw<BadRequestException>().WithMessage($"*{reason}*");
        }

        [Fact]
        public void RefusesAFileThatIsNotUtf8_OrHasNoHeader()
        {
            ((Action)(() => QuizCsv.Parse(new byte[] { 0x71, 0xE0, 0x2C }))).Should().Throw<BadRequestException>().WithMessage("*UTF-8*");
            ((Action)(() => Parse("Q,single,a|b,a"))).Should().Throw<BadRequestException>().WithMessage("*missing*");
        }
    }
}
