using Application.Features.Assignments;
using FluentAssertions;
using Xunit;

namespace UnitTests.Application.Features
{
    public class GradeExportAndFileTests
    {
        [Theory]
        [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
        [InlineData("@cmd", "\"'@cmd\"")]
        [InlineData("Nguyễn An", "\"Nguyễn An\"")]
        public void ACellIsNeverAFormula(string name, string cell) => ExportGradesQueryHandler.Cell(name).Should().Be(cell);

        [Fact]
        public void AFileIsNamedByWhatItIs_NotByWhatTheClientSays()
        {
            SubmissionFileType.Detect("MZ program"u8.ToArray()).Should().BeNull();
            SubmissionFileType.Detect(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 })!.Value.ContentType.Should().Be("image/jpeg");
            SubmissionFileType.SafeName("C:\\x\\bài làm.exe", ".pdf").Should().Be("bài làm.pdf");
            SubmissionFileType.SafeName("", ".png").Should().Be("file.png");
        }
    }
}
