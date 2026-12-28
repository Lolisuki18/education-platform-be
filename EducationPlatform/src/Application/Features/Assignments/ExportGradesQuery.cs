using System.Globalization;
using System.Text;
using Application.Exceptions;
using Application.Interface;
using Domain.CourseManagement.Entity;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Assignments
{
    /// <summary>
    /// The marks of a course as CSV (UTF-8 with BOM, for Excel): one line per submission, and one empty line for a student who
    /// has sent nothing, so the whole class is there.
    /// </summary>
    public class ExportGradesQuery : IRequest<byte[]>
    {
        public Guid CourseID { get; set; }
        public char Separator { get; set; } = ',';
    }

    public class ExportGradesQueryHandler : IRequestHandler<ExportGradesQuery, byte[]>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public ExportGradesQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<byte[]> Handle(ExportGradesQuery request, CancellationToken ct)
        {
            if (!await _db.Courses.AsNoTracking().AnyAsync(c => c.CourseID == request.CourseID && c.TeacherID == _currentUser.Id, ct))
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            // shortcut: the whole class is built in memory, stream it if a course reaches tens of thousands of students
            var students = await _db.Enrollments.AsNoTracking()
                .Where(e => e.CourseID == request.CourseID)
                .Select(e => new
                {
                    e.EnrollmentID,
                    e.StudentID,
                    e.EnrolledAt,
                    e.CourseVersionID,
                    Name = _db.Users.Where(u => u.UserID == e.StudentID).Select(u => u.Name).FirstOrDefault(),
                    e.CourseProgress.CompletionRate,
                    // Quizzes can be retried: one counts as right once it has been answered correctly
                    QuizCorrect = e.CourseProgress.ChapterProgresses.SelectMany(c => c.LessonProgresses).SelectMany(p => p.QuizProgresses).Count(q => q.IsCorrect)
                })
                .ToListAsync(ct);

            // Out of the quizzes of the version each student is learning, answered or not
            var versions = students.Select(s => s.CourseVersionID).Distinct().ToList();
            var quizTotals = (await _db.Chapters.AsNoTracking()
                    .Where(c => versions.Contains(c.CourseVersionID))
                    .Select(c => new { c.CourseVersionID, Count = c.Lessons.SelectMany(l => l.Quizzes).Count() })
                    .ToListAsync(ct))
                .GroupBy(c => c.CourseVersionID)
                .ToDictionary(g => g.Key, g => g.Sum(c => c.Count));
            var submissions = (await _db.AssignmentSubmissions.AsNoTracking()
                    .Where(s => _db.Enrollments.Any(e => e.EnrollmentID == s.EnrollmentID && e.CourseID == request.CourseID))
                    .Select(s => new
                    {
                        s.EnrollmentID,
                        s.Score,
                        s.SubmittedAt,
                        s.GradedAt,
                        Assignment = _db.Assignments.Where(a => a.AssignmentID == s.AssignmentID).Select(a => new { a.Title, a.MaxScore, a.DueDays }).FirstOrDefault()
                    })
                    .ToListAsync(ct))
                .ToLookup(s => s.EnrollmentID);

            var csv = new StringBuilder();
            void Line(params object?[] cells) => csv.Append(string.Join(request.Separator, cells.Select(Cell))).Append("\r\n");

            Line("student_id", "student_name", "completion_percent", "quiz_correct", "quiz_total", "assignment", "score", "max_score", "due_at_utc", "submitted_at_utc", "late", "graded_at_utc");
            foreach (var student in students.OrderBy(s => s.Name).ThenBy(s => s.StudentID))
            {
                var sent = submissions[student.EnrollmentID].OrderBy(s => s.Assignment?.Title).ToList();
                var quizTotal = quizTotals.GetValueOrDefault(student.CourseVersionID);
                if (sent.Count == 0)
                    Line(student.StudentID, student.Name, student.CompletionRate, student.QuizCorrect, quizTotal, null, null, null, null, null, null, null);
                foreach (var s in sent)
                {
                    var dueAt = Assignment.DueAt(student.EnrolledAt, s.Assignment?.DueDays);
                    Line(student.StudentID, student.Name, student.CompletionRate, student.QuizCorrect, quizTotal, s.Assignment?.Title, s.Score,
                        s.Assignment?.MaxScore, dueAt, s.SubmittedAt, dueAt == null ? null : s.SubmittedAt > dueAt ? "yes" : "no", s.GradedAt);
                }
            }

            return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        }

        /// <summary>Always quoted. Text a spreadsheet would run as a formula (names are typed by users) gets a leading quote.</summary>
        public static string Cell(object? value)
        {
            var text = value switch
            {
                null => string.Empty,
                DateTime d => d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString() ?? string.Empty
            };
            if (value is string && text.Length > 0 && "=+-@\t\r".Contains(text[0]))
                text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
    }
}
