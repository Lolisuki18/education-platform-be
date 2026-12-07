using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Enum;
using Domain.Exceptions;
using FluentAssertions;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace UnitTests.DomainTests.CourseManagement
{
    /// <summary>The content of a course is kept in versions; the course is on sale while one of them is published.</summary>
    public class CourseVersionTests
    {
        private static Course NewCourse() => new(
            Guid.NewGuid(), "Title", "Description", 100m, "t.png", "slug", "p", "o",
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow);

        [Fact]
        public void ANewCourse_StartsWithItsFirstVersion_InReview()
        {
            var course = NewCourse();

            var version = course.Versions.Should().ContainSingle().Subject;
            version.Number.Should().Be(1);
            version.Status.Should().Be(CourseVersionStatus.InReview);
            course.WorkingVersion.Should().BeSameAs(version);
            course.LiveVersion.Should().BeNull();
        }

        [Fact]
        public void AChapter_BelongsToTheVersionItWasAddedTo()
        {
            var course = NewCourse();

            var chapter = course.AddChapter("Chapter", "d", 1);

            chapter.CourseVersionID.Should().Be(course.WorkingVersion!.CourseVersionID);
            course.ChaptersOf(course.WorkingVersion.CourseVersionID).Should().ContainSingle();
        }

        [Fact]
        public void Approving_PublishesTheVersion_AndPutsTheCourseOnSale()
        {
            var course = NewCourse();

            course.ReviewCourse(null, null, "good", Guid.NewGuid());

            course.LiveVersion!.Number.Should().Be(1);
            course.LiveVersion.PublishedAt.Should().NotBeNull();
            course.Status.Should().Be(CourseStatus.Published);
        }

        [Fact]
        public void Rejecting_RejectsTheVersion_AndTakesTheCourseOffTheCatalogue()
        {
            var course = NewCourse();

            course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, null, "no", Guid.NewGuid());

            course.Versions.Single().Status.Should().Be(CourseVersionStatus.Rejected);
            course.LiveVersion.Should().BeNull();
            course.Status.Should().Be(CourseStatus.Rejected);
        }

        [Fact]
        public void ARejectedVersion_ThatWasNeverPublished_StaysOpenForEditing()
        {
            var course = NewCourse();
            course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, null, "no", Guid.NewGuid());

            course.WorkingVersion.Should().NotBeNull();
        }

        [Fact]
        public void ACourseTakenDownByAComplaint_LosesItsLiveVersion_ButTheVersionIsNotEditable()
        {
            var course = NewCourse();
            course.ReviewCourse(null, null, null, Guid.NewGuid());

            course.RejectByComplaint("upheld");

            course.LiveVersion.Should().BeNull();
            course.Status.Should().Be(CourseStatus.Rejected);
            // Students are pinned to it, so it must not be edited in place
            course.WorkingVersion.Should().BeNull();
        }

        [Fact]
        public void ATakenDownCourse_CanBeSubmittedAgain_AsTheSameVersion()
        {
            var course = NewCourse();
            course.ReviewCourse(null, null, null, Guid.NewGuid());
            course.RejectByComplaint("upheld");

            course.Resubmit(course.TeacherID);

            course.Versions.Single().Status.Should().Be(CourseVersionStatus.InReview);
            course.Status.Should().Be(CourseStatus.InReview);
        }

        [Fact]
        public void AChapterCannotBeAdded_WhenNoVersionIsOpen()
        {
            var course = NewCourse();
            course.ReviewCourse(null, null, null, Guid.NewGuid());

            Action act = () => course.AddChapter("Chapter", "d", 1);

            act.Should().Throw<DomainException>();
        }

        private static Course PublishedCourseWithContent()
        {
            var course = NewCourse();
            var chapter = course.AddChapter("Chapter 1", "Basics", 1);
            var lesson = chapter.AddLesson("Lesson 1", "Know it", "Intro", "https://example.com/v");
            var quiz = lesson.AddQuiz("1 + 1?", "easy");
            quiz.AddAnswer(QuizType.SingleChoice, new[] { "2" }, new[] { "1", "2" });
            lesson.AddMaterial("Notes", "pdf", "https://example.com/n.pdf", MaterialType.Document);
            lesson.AddAssignment("Homework", "do it", 10);
            course.ReviewCourse(null, null, null, Guid.NewGuid());
            return course;
        }

        [Fact]
        public void ADraft_IsACopyOfThePublishedVersion_WithNewIds()
        {
            var course = PublishedCourseWithContent();
            var live = course.LiveVersion!;

            var draft = course.StartDraft(course.TeacherID);

            draft.Number.Should().Be(2);
            draft.Status.Should().Be(CourseVersionStatus.Draft);
            var original = course.ChaptersOf(live.CourseVersionID).Single();
            var copy = course.ChaptersOf(draft.CourseVersionID).Single();
            copy.ChapterID.Should().NotBe(original.ChapterID);
            copy.SourceChapterID.Should().Be(original.ChapterID);
            copy.Title.Should().Be(original.Title);

            var lesson = copy.Lessons.Single();
            lesson.LessonID.Should().NotBe(original.Lessons.Single().LessonID);
            lesson.SourceLessonID.Should().Be(original.Lessons.Single().LessonID);
            lesson.Quizzes.Single().Answer.CorrectAnswers.Should().Equal("2");
            lesson.Quizzes.Single().QuizID.Should().NotBe(original.Lessons.Single().Quizzes.Single().QuizID);
            lesson.Quizzes.Single().SourceQuizID.Should().Be(original.Lessons.Single().Quizzes.Single().QuizID);
            lesson.Materials.Should().ContainSingle();
            lesson.Assignments.Should().ContainSingle();
        }

        [Fact]
        public void StartingADraft_LeavesThePublishedVersionAndTheCourseStatusAlone()
        {
            var course = PublishedCourseWithContent();
            var live = course.LiveVersion!;

            course.StartDraft(course.TeacherID);

            course.LiveVersion.Should().BeSameAs(live);
            course.Status.Should().Be(CourseStatus.Published);
            course.ChaptersOf(live.CourseVersionID).Should().ContainSingle();
        }

        [Fact]
        public void OnlyOneVersionCanBeWorkedOnAtATime()
        {
            var course = PublishedCourseWithContent();
            course.StartDraft(course.TeacherID);

            Action act = () => course.StartDraft(course.TeacherID);

            act.Should().Throw<DomainException>();
        }

        [Fact]
        public void ACourseNeverPublished_CannotHaveADraft()
        {
            var course = NewCourse();

            Action act = () => course.StartDraft(course.TeacherID);

            act.Should().Throw<DomainException>();
        }

        [Fact]
        public void ADraft_CanOnlyBeStartedByTheTeacherOfTheCourse()
        {
            var course = PublishedCourseWithContent();

            Action act = () => course.StartDraft(Guid.NewGuid());

            act.Should().Throw<DomainException>();
        }

        [Fact]
        public void Approving_ADraft_MakesItLive_AndSupersedesTheOldVersion()
        {
            var course = PublishedCourseWithContent();
            var first = course.LiveVersion!;
            var draft = course.StartDraft(course.TeacherID);
            course.SubmitDraft(course.TeacherID);

            course.ReviewCourse(null, null, "ok", Guid.NewGuid());

            course.LiveVersion.Should().BeSameAs(draft);
            first.Status.Should().Be(CourseVersionStatus.Superseded);
            course.Status.Should().Be(CourseStatus.Published);
        }

        [Fact]
        public void Rejecting_ADraft_LeavesThePublishedVersionOnSale()
        {
            var course = PublishedCourseWithContent();
            var first = course.LiveVersion!;
            var draft = course.StartDraft(course.TeacherID);
            course.SubmitDraft(course.TeacherID);

            course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, null, "no", Guid.NewGuid());

            draft.Status.Should().Be(CourseVersionStatus.Rejected);
            course.LiveVersion.Should().BeSameAs(first);
            course.Status.Should().Be(CourseStatus.Published);
            // and the teacher can keep working on the rejected draft
            course.WorkingVersion.Should().BeSameAs(draft);
        }

        [Fact]
        public void TheReview_OnlyMarksTheChaptersOfTheVersionItJudged()
        {
            var course = PublishedCourseWithContent();
            var oldChapter = course.ChaptersOf(course.LiveVersion!.CourseVersionID).Single();
            var draft = course.StartDraft(course.TeacherID);
            course.SubmitDraft(course.TeacherID);
            var newChapter = course.ChaptersOf(draft.CourseVersionID).Single();

            course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, new List<(Guid, string)> { (newChapter.ChapterID, "bad") }, "no", Guid.NewGuid());

            newChapter.IsViolated.Should().BeTrue();
            oldChapter.IsViolated.Should().BeFalse();
        }

        [Fact]
        public void AChapterOfAnotherVersion_CannotBeMarkedAsViolated()
        {
            var course = PublishedCourseWithContent();
            var oldChapter = course.ChaptersOf(course.LiveVersion!.CourseVersionID).Single();
            course.StartDraft(course.TeacherID);
            course.SubmitDraft(course.TeacherID);

            Action act = () => course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, new List<(Guid, string)> { (oldChapter.ChapterID, "bad") }, "no", Guid.NewGuid());

            act.Should().Throw<DomainException>();
        }

        [Fact]
        public void AnEmptyDraft_CannotBeSubmitted()
        {
            var course = NewCourse();
            course.ReviewCourse(null, null, null, Guid.NewGuid());
            course.StartDraft(course.TeacherID);

            Action act = () => course.SubmitDraft(course.TeacherID);

            act.Should().Throw<DomainException>().WithMessage("*at least one chapter*");
        }

        [Fact]
        public void ADraftThatWasNotSubmitted_IsNeverReviewed_TheLiveVersionIsJudgedInstead()
        {
            var course = PublishedCourseWithContent();
            course.StartDraft(course.TeacherID);

            // With nothing waiting, the review is of the published version (a takedown) and never of the draft
            course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, null, "no", Guid.NewGuid());

            course.Versions.Single(v => v.Number == 1).Status.Should().Be(CourseVersionStatus.Rejected);
            course.Versions.Single(v => v.Number == 2).Status.Should().Be(CourseVersionStatus.Draft);
        }
    }
}
