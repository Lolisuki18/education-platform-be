using System.Text;
using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Enum;
using Mediation;
using Microsoft.VisualBasic.FileIO;

namespace Application.Features.Courses.Editing
{
    public sealed record ImportedQuiz(string Question, QuizType Type, List<string> Options, List<string> Answers, bool? TrueOrFalse, string? Note);

    /// <summary>
    /// Quizzes written in a spreadsheet and saved as "CSV UTF-8". The first line names the columns:
    /// question, type (single / multiple / truefalse), options, answers, note (optional). Options and answers are separated by |.
    /// Both commas and semicolons work (Excel writes semicolons with a Vietnamese locale).
    /// </summary>
    public static class QuizCsv
    {
        public const int MaxRows = 200;
        public const int MaxBytes = 256 * 1024;

        public static List<ImportedQuiz> Parse(byte[] file)
        {
            if (file.Length == 0 || file.Length > MaxBytes)
                throw new BadRequestException($"The file must be a CSV of at most {MaxBytes / 1024} KB.");

            string text;
            try
            {
                text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(file).TrimStart('\uFEFF');
            }
            catch (DecoderFallbackException)
            {
                throw new BadRequestException("The file is not UTF-8. In Excel, save it as \"CSV UTF-8\".");
            }

            var header = text.Split('\n', 2)[0];
            using var parser = new TextFieldParser(new StringReader(text)) { HasFieldsEnclosedInQuotes = true };
            parser.SetDelimiters(header.Contains(';') ? ";" : ",");

            var columns = (Read(parser) ?? Array.Empty<string>()).Select(c => c.Trim().ToLowerInvariant()).ToList();
            int Column(string name) => columns.IndexOf(name);
            var missing = new[] { "question", "type", "answers" }.Where(c => Column(c) < 0).ToList();
            if (missing.Count > 0)
                throw new BadRequestException($"The first line must name the columns; missing: {string.Join(", ", missing)}.");

            var quizzes = new List<ImportedQuiz>();
            var errors = new List<string>();
            var row = 1;
            while (!parser.EndOfData)
            {
                var fields = Read(parser);
                row++;
                if (fields == null || fields.All(string.IsNullOrWhiteSpace))
                    continue;
                if (quizzes.Count + errors.Count >= MaxRows)
                    throw new BadRequestException($"At most {MaxRows} questions per file.");

                string Cell(string name) => Column(name) is var i && i >= 0 && i < fields.Length ? fields[i].Trim() : string.Empty;
                List<string> Items(string name) => Cell(name).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

                var question = Cell("question");
                var options = Items("options");
                var answers = Items("answers");
                var note = Cell("note") is { Length: > 0 } n ? n : null;
                string? error = null;
                QuizType type = default;
                bool? trueOrFalse = null;

                switch (Cell("type").ToLowerInvariant())
                {
                    case "single": type = QuizType.SingleChoice; break;
                    case "multiple": type = QuizType.MultipleChoice; break;
                    case "truefalse": type = QuizType.TrueFalse; break;
                    default: error = "type must be single, multiple or truefalse"; break;
                }

                if (question.Length == 0)
                    error = "the question is empty";
                else if (type == QuizType.TrueFalse)
                {
                    trueOrFalse = answers.Count == 1 ? answers[0].ToLowerInvariant() switch { "true" or "đúng" => true, "false" or "sai" => false, _ => null } : null;
                    if (trueOrFalse == null)
                        error = "a truefalse question needs the answer true or false";
                }
                else if (error == null)
                {
                    if (options.Count < 2)
                        error = "give at least two options, separated by |";
                    else if (answers.Count == 0 || answers.Any(a => !options.Contains(a, StringComparer.OrdinalIgnoreCase)))
                        error = "every answer must be one of the options";
                    else if (type == QuizType.SingleChoice && answers.Count != 1)
                        error = "a single question has exactly one answer";
                }

                if (question.Length > 2000 || note?.Length > 2000)
                    error = "the question and the note can be at most 2000 characters";

                if (error != null)
                    errors.Add($"Row {row}: {error}.");
                else
                    quizzes.Add(new ImportedQuiz(question, type, options, answers, trueOrFalse, note));
            }

            // All or nothing: a half-imported file is harder to fix than a refused one
            if (errors.Count > 0)
                throw new BadRequestException("Nothing was imported. " + string.Join(" ", errors.Take(10)));
            if (quizzes.Count == 0)
                throw new BadRequestException("The file has no questions.");
            return quizzes;
        }

        private static string[]? Read(TextFieldParser parser)
        {
            try
            {
                return parser.ReadFields();
            }
            catch (MalformedLineException)
            {
                throw new BadRequestException($"Line {parser.ErrorLineNumber} is not valid CSV (check the quotes).");
            }
        }
    }

    public class ImportQuizzesCommand : IRequest<int>, ICourseEdit
    {
        public Guid CourseID { get; set; }
        public int? ExpectedRevision { get; set; }
        public int Revision { get; set; }
        public Guid LessonID { get; set; }
        public byte[] File { get; set; } = Array.Empty<byte>();
    }

    public class ImportQuizzesCommandHandler : CourseEditHandler<ImportQuizzesCommand, int>
    {
        public ImportQuizzesCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override int Apply(Course course, ImportQuizzesCommand c)
        {
            var quizzes = QuizCsv.Parse(c.File);
            foreach (var q in quizzes)
                course.AppendQuiz(c.LessonID, q.Question, q.Note, q.Type, q.Answers, q.Options, q.TrueOrFalse);
            return quizzes.Count;
        }
    }
}
