using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Enum;
using Domain.CourseManagement.ValueObject;
using FluentAssertions;
using System;
using System.Linq;
using Xunit;

namespace UnitTests.DomainTests.CourseManagement
{
    public class CourseVersionDiffTests
    {
        private static Course PublishedCourse()
        {
            var course = new Course(Guid.NewGuid(), "T", "D", 1m, "t.png", "s", "p", "o", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow);
            var chapter = course.AddChapter("Chapter 1", "Basics", 1);
            var lesson = chapter.AddLesson("Lesson 1", "Know it", "Intro", "https://example.com/v1");
            lesson.AddQuiz("1 + 1?", null).AddAnswer(QuizType.SingleChoice, new[] { "2" }, new[] { "1", "2" });
            chapter.AddLesson("Lesson 2", "o", "d", "https://example.com/v2");
            course.ReviewCourse(null, null, null, Guid.NewGuid());
            return course;
        }

        private static CourseVersionDiff DiffOfDraft(Course course) =>
            CourseVersionDiff.Between(
                course.LiveVersion!.CourseVersionID, course.ChaptersOf(course.LiveVersion.CourseVersionID),
                course.WorkingVersion!.CourseVersionID, course.ChaptersOf(course.WorkingVersion.CourseVersionID));

        [Fact]
        public void AnUntouchedDraft_DiffersFromNothing()
        {
            var course = PublishedCourse();
            course.StartDraft(course.TeacherID);

            DiffOfDraft(course).Changes.Should().BeEmpty();
        }

        [Fact]
        public void ARenamedLesson_IsChanged_NotRemovedAndAdded()
        {
            var course = PublishedCourse();
            course.StartDraft(course.TeacherID);
            var lesson = course.ChaptersOf(course.WorkingVersion!.CourseVersionID).Single().Lessons.First(l => l.Title == "Lesson 1");

            course.ChangeLesson(lesson.LessonID, "Lesson one", "Know it", "Intro", "https://example.com/other");

            var change = DiffOfDraft(course).Changes.Should().ContainSingle().Subject;
            change.Kind.Should().Be(ChangeKind.Changed);
            change.Type.Should().Be("Lesson");
            change.Path.Should().Be("Chapter 1");
            change.Details.Should().Contain(d => d.StartsWith("Title")).And.Contain("Video replaced");
        }

        [Fact]
        public void AddedAndRemovedElements_AreListed_WithTheirPlace()
        {
            var course = PublishedCourse();
            course.StartDraft(course.TeacherID);
            var chapter = course.ChaptersOf(course.WorkingVersion!.CourseVersionID).Single();
            var lesson2 = chapter.Lessons.First(l => l.Title == "Lesson 2");

            course.DropLesson(lesson2.LessonID);
            course.AppendChapter("Chapter 2", null);
            var kept = chapter.Lessons.Single();
            course.AppendMaterial(kept.LessonID, "Notes", "d", "https://example.com/n.pdf", MaterialType.Pdf);

            var diff = DiffOfDraft(course);

            diff.Changes.Should().Contain(c => c.Kind == ChangeKind.Removed && c.Type == "Lesson" && c.Title == "Lesson 2");
            diff.Changes.Should().Contain(c => c.Kind == ChangeKind.Added && c.Type == "Chapter" && c.Title == "Chapter 2");
            diff.Changes.Should().Contain(c => c.Kind == ChangeKind.Added && c.Type == "Material" && c.Path == "Lesson 1");
            (diff.Added, diff.Removed, diff.Changed).Should().Be((2, 1, 0));
        }

        [Fact]
        public void AChangedRightAnswer_IsFlagged_AChangedOptionIsNot()
        {
            var course = PublishedCourse();
            course.StartDraft(course.TeacherID);
            var quiz = course.ChaptersOf(course.WorkingVersion!.CourseVersionID).Single().Lessons.First(l => l.Title == "Lesson 1").Quizzes.Single();

            course.ChangeQuiz(quiz.QuizID, "1 + 1?", null, QuizType.SingleChoice, new[] { "2" }, new[] { "1", "2", "3" }, null);
            DiffOfDraft(course).Changes.Should().ContainSingle().Which.Details.Should().ContainSingle(d => d.Contains("Options"));

            course.ChangeQuiz(quiz.QuizID, "1 + 1?", null, QuizType.SingleChoice, new[] { "1" }, new[] { "1", "2" }, null);
            DiffOfDraft(course).Changes.Should().ContainSingle().Which.Details.Should().ContainSingle(d => d.Contains("Right answer"));
        }

        [Fact]
        public void AFirstVersion_IsEntirelyNew()
        {
            var course = PublishedCourse();
            var live = course.LiveVersion!;

            var diff = CourseVersionDiff.Between(null, Array.Empty<Chapter>(), live.CourseVersionID, course.ChaptersOf(live.CourseVersionID));

            diff.FromVersionID.Should().BeNull();
            diff.Changes.Should().OnlyContain(c => c.Kind == ChangeKind.Added);
            diff.Changes.Should().Contain(c => c.Type == "Chapter").And.Contain(c => c.Type == "Lesson");
        }
    }
}
