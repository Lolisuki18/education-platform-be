using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Enum;
using Domain.Exceptions;
using FluentAssertions;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace UnitTests.DomainTests.CourseManagement
{
    /// <summary>The teacher changes the version being worked on, and nothing else.</summary>
    public class CourseEditingTests
    {
        private static Course NewCourse() => new(
            Guid.NewGuid(), "Title", "Description", 100m, "t.png", "slug", "p", "o",
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow);

        /// <summary>A published course with one chapter, one lesson and one quiz, and a draft copy of it.</summary>
        private static (Course Course, Guid DraftId) CourseWithADraft()
        {
            var course = NewCourse();
            var chapter = course.AddChapter("Chapter 1", "Basics", 1);
            var lesson = chapter.AddLesson("Lesson 1", "Know it", "Intro", "https://example.com/v");
            lesson.AddQuiz("1 + 1?", null).AddAnswer(QuizType.SingleChoice, new[] { "2" }, new[] { "1", "2" });
            course.ReviewCourse(null, null, null, Guid.NewGuid());
            var draft = course.StartDraft(course.TeacherID);
            return (course, draft.CourseVersionID);
        }

        private static List<Chapter> DraftChapters(Course course, Guid draftId) => course.ChaptersOf(draftId).OrderBy(c => c.Order).ToList();

        [Fact]
        public void EveryChange_MovesTheRevisionOfTheVersionBeingEdited_AndOnlyThatOne()
        {
            var (course, draftId) = CourseWithADraft();
            var draft = course.WorkingVersion!;
            var live = course.LiveVersion!;
            var before = draft.Revision;
            var liveBefore = live.Revision;

            course.AppendChapter("Chapter 2", null);

            draft.Revision.Should().BeGreaterThan(before);
            live.Revision.Should().Be(liveBefore);
        }

        [Fact]
        public void ADiscardedDraft_TakesItsChaptersWithIt_AndLeavesTheVersionOnSale()
        {
            var (course, draftId) = CourseWithADraft();
            course.AppendChapter("Only in the draft", null);
            var liveId = course.LiveVersion!.CourseVersionID;

            course.DiscardDraft();

            course.Versions.Should().ContainSingle().Which.CourseVersionID.Should().Be(liveId);
            course.ChaptersOf(draftId).Should().BeEmpty();
            course.ChaptersOf(liveId).Should().ContainSingle();
            course.Status.Should().Be(Domain.CourseManagement.Enum.CourseStatus.Published);
            course.WorkingVersion.Should().BeNull();
        }

        [Fact]
        public void ADraft_CanStartFromAnOlderVersion_ToGoBackToIt()
        {
            var (course, _) = CourseWithADraft();
            var firstId = course.LiveVersion!.CourseVersionID;
            course.AppendChapter("Only in the second version", null);
            course.SubmitDraft(course.TeacherID);
            course.ReviewCourse(null, null, null, Guid.NewGuid());
            course.ChaptersOf(course.LiveVersion!.CourseVersionID).Should().HaveCount(2);

            var back = course.StartDraft(course.TeacherID, firstId);

            course.ChaptersOf(back.CourseVersionID).Should().HaveCount(1);
            back.Number.Should().Be(3);

            Action unknown = () => course.DiscardDraft();
            unknown.Should().NotThrow();
            Action neverPublished = () => course.StartDraft(course.TeacherID, Guid.NewGuid());
            neverPublished.Should().Throw<DomainException>();
        }

        [Fact]
        public void ADraftInReview_OrAFirstVersion_CannotBeDiscarded()
        {
            var (course, _) = CourseWithADraft();
            course.SubmitDraft(course.TeacherID);
            Action inReview = () => course.DiscardDraft();
            inReview.Should().Throw<DomainException>().WithMessage("*waiting for a review*");

            var first = NewCourse();
            Action firstVersion = () => first.DiscardDraft();
            firstVersion.Should().Throw<DomainException>();
        }

        [Fact]
        public void ApprovingANewVersion_AnnouncesItOnlyWhenItReplacesOne()
        {
            var first = NewCourse();
            first.ReviewCourse(null, null, null, Guid.NewGuid());
            first.DomainEvents.OfType<Domain.CourseManagement.Events.CourseNewVersionPublishedEvent>().Should().BeEmpty();

            var (course, _) = CourseWithADraft();
            course.ClearDomainEvents();
            course.SubmitDraft(course.TeacherID);
            course.ReviewCourse(null, null, null, Guid.NewGuid());

            course.DomainEvents.OfType<Domain.CourseManagement.Events.CourseNewVersionPublishedEvent>()
                .Should().ContainSingle().Which.VersionNumber.Should().Be(2);
        }

        [Fact]
        public void ACourseWithoutAWorkingVersion_CannotBeEdited()
        {
            var course = NewCourse();
            course.ReviewCourse(null, null, null, Guid.NewGuid());

            Action act = () => course.AppendChapter("New", null);

            act.Should().Throw<DomainException>().WithMessage("*start a new version*");
        }

        [Fact]
        public void AVersionUnderReview_CannotBeChanged()
        {
            var (course, _) = CourseWithADraft();
            course.SubmitDraft(course.TeacherID);

            Action act = () => course.AppendChapter("New", null);

            act.Should().Throw<DomainException>().WithMessage("*waiting for a review*");
        }

        [Fact]
        public void ARejectedVersion_CanBeChangedAgain()
        {
            var (course, _) = CourseWithADraft();
            course.SubmitDraft(course.TeacherID);
            course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, null, "no", Guid.NewGuid());

            var chapter = course.AppendChapter("Extra", null);

            chapter.Title.Should().Be("Extra");
        }

        [Fact]
        public void AChapter_IsAddedAtTheEnd_OfTheDraftOnly()
        {
            var (course, draftId) = CourseWithADraft();
            var liveBefore = course.ChaptersOf(course.LiveVersion!.CourseVersionID).Count();

            var added = course.AppendChapter("Chapter 2", "More");

            added.Order.Should().Be(2);
            added.CourseVersionID.Should().Be(draftId);
            course.ChaptersOf(course.LiveVersion.CourseVersionID).Should().HaveCount(liveBefore);
        }

        [Fact]
        public void RemovingAChapter_NumbersTheOthersAgain()
        {
            var (course, draftId) = CourseWithADraft();
            var second = course.AppendChapter("Chapter 2", null);
            var third = course.AppendChapter("Chapter 3", null);
            var first = DraftChapters(course, draftId).First();

            course.DropChapter(first.ChapterID);

            second.Order.Should().Be(1);
            third.Order.Should().Be(2);
        }

        [Fact]
        public void TheChapters_CanBeReordered_ButOnlyWithAllOfThem()
        {
            var (course, draftId) = CourseWithADraft();
            var second = course.AppendChapter("Chapter 2", null);
            var first = DraftChapters(course, draftId).First();

            course.ReorderChapters(new[] { second.ChapterID, first.ChapterID });

            second.Order.Should().Be(1);
            first.Order.Should().Be(2);
            Action missing = () => course.ReorderChapters(new[] { second.ChapterID });
            missing.Should().Throw<DomainException>();
            Action twice = () => course.ReorderChapters(new[] { second.ChapterID, second.ChapterID });
            twice.Should().Throw<DomainException>();
        }

        [Fact]
        public void AChapterOfThePublishedVersion_CannotBeChanged()
        {
            var (course, _) = CourseWithADraft();
            var published = course.ChaptersOf(course.LiveVersion!.CourseVersionID).Single();

            Action act = () => course.ChangeChapter(published.ChapterID, "Hacked", null);

            act.Should().Throw<DomainException>().WithMessage("*does not belong*");
        }

        [Fact]
        public void ALesson_CanBeAdded_ChangedAndRemoved()
        {
            var (course, draftId) = CourseWithADraft();
            var chapter = DraftChapters(course, draftId).Single();

            var lesson = course.AppendLesson(chapter.ChapterID, "Lesson 2", "Goals", "Desc", "https://example.com/2");
            course.ChangeLesson(lesson.LessonID, "Lesson 2b", "Goals", "Desc", "https://example.com/3");
            lesson.Title.Should().Be("Lesson 2b");
            lesson.VideoUrl.Should().Be("https://example.com/3");
            lesson.Order.Should().Be(2);

            course.DropLesson(chapter.Lessons.First().LessonID);
            lesson.Order.Should().Be(1);
            chapter.Lessons.Should().ContainSingle();
        }

        [Fact]
        public void ALessonVideo_MustBeASafeLink()
        {
            var (course, draftId) = CourseWithADraft();
            var lesson = DraftChapters(course, draftId).Single().Lessons.Single();

            Action act = () => course.ChangeLesson(lesson.LessonID, "T", "O", "D", "javascript:alert(1)");

            act.Should().Throw<DomainException>();
        }

        [Fact]
        public void TheLessons_CanBeReordered()
        {
            var (course, draftId) = CourseWithADraft();
            var chapter = DraftChapters(course, draftId).Single();
            var second = course.AppendLesson(chapter.ChapterID, "Lesson 2", "Goals", "Desc", "https://example.com/2");
            var first = chapter.Lessons.First(l => l != second);

            course.ReorderLessons(chapter.ChapterID, new[] { second.LessonID, first.LessonID });

            second.Order.Should().Be(1);
            first.Order.Should().Be(2);
        }

        [Fact]
        public void AQuiz_CanChangeItsKind()
        {
            var (course, draftId) = CourseWithADraft();
            var quiz = DraftChapters(course, draftId).Single().Lessons.Single().Quizzes.Single();

            course.ChangeQuiz(quiz.QuizID, "The sky is blue", "daytime", QuizType.TrueFalse, null, null, true);

            quiz.Question.Should().Be("The sky is blue");
            quiz.Answer.Type.Should().Be(QuizType.TrueFalse);
            quiz.Answer.CorrectAnswers.Should().Equal("True");
        }

        [Fact]
        public void AQuiz_CanBeAddedAndRemoved()
        {
            var (course, draftId) = CourseWithADraft();
            var lesson = DraftChapters(course, draftId).Single().Lessons.Single();

            var added = course.AppendQuiz(lesson.LessonID, "2 + 2?", null, QuizType.SingleChoice, new[] { "4" }, new[] { "3", "4" }, null);
            lesson.Quizzes.Should().HaveCount(2);
            course.DropQuiz(added.QuizID);

            lesson.Quizzes.Should().ContainSingle();
        }

        [Fact]
        public void TheQuizOfThePublishedVersion_IsNotReachable()
        {
            var (course, _) = CourseWithADraft();
            var publishedQuiz = course.ChaptersOf(course.LiveVersion!.CourseVersionID).Single().Lessons.Single().Quizzes.Single();

            Action change = () => course.ChangeQuiz(publishedQuiz.QuizID, "Q", null, QuizType.TrueFalse, null, null, true);
            Action drop = () => course.DropQuiz(publishedQuiz.QuizID);

            change.Should().Throw<DomainException>();
            drop.Should().Throw<DomainException>();
        }

        [Fact]
        public void AMaterial_AndAnAssignment_CanBeAddedChangedAndRemoved()
        {
            var (course, draftId) = CourseWithADraft();
            var lesson = DraftChapters(course, draftId).Single().Lessons.Single();

            var material = course.AppendMaterial(lesson.LessonID, "Notes", "pdf", "https://example.com/n.pdf", MaterialType.Document);
            course.ChangeMaterial(material.MaterialID, "Notes v2", "pdf", "https://example.com/n2.pdf", MaterialType.Document);
            material.Name.Should().Be("Notes v2");
            course.DropMaterial(material.MaterialID);
            lesson.Materials.Should().BeEmpty();

            var assignment = course.AppendAssignment(lesson.LessonID, "Homework", "do it", 10);
            course.ChangeAssignment(assignment.AssignmentID, "Homework 2", "do it", 20);
            assignment.MaxScore.Should().Be(20);
            course.DropAssignment(assignment.AssignmentID);
            lesson.Assignments.Should().BeEmpty();
        }

        [Fact]
        public void TheDetails_OfACourseOnSale_WaitInTheDraftUntilItIsApproved()
        {
            var (course, _) = CourseWithADraft();
            var grade = Guid.NewGuid();

            course.UpdateDetails("New title", "New description", "new.png", "p2", "o2", grade, course.SubjectID);

            course.Title.Should().Be("Title");
            course.ThumbnailName.Should().Be("t.png");
            var draft = course.WorkingVersion!;
            draft.PendingTitle.Should().Be("New title");
            draft.PendingThumbnailName.Should().Be("new.png");

            course.SubmitDraft(course.TeacherID);
            course.ClearDomainEvents();
            course.ReviewCourse(null, null, null, Guid.NewGuid());

            course.Title.Should().Be("New title");
            course.Description.Should().Be("New description");
            course.ThumbnailName.Should().Be("new.png");
            course.GradeID.Should().Be(grade);
            course.LiveVersion!.HasPendingChanges.Should().BeFalse();
            course.DomainEvents.OfType<Domain.CourseManagement.Events.CourseNewVersionPublishedEvent>()
                .Should().ContainSingle().Which.ReplacedThumbnail.Should().Be("t.png");
        }

        [Fact]
        public void ARejectedDraft_KeepsItsPendingDetails_ForTheTeacherToFix()
        {
            var (course, _) = CourseWithADraft();
            course.ChangeThumbnail("pending.png");
            course.SubmitDraft(course.TeacherID);
            course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, null, "no", Guid.NewGuid());

            course.ThumbnailName.Should().Be("t.png");
            course.WorkingVersion!.PendingThumbnailName.Should().Be("pending.png");
        }

        [Fact]
        public void OnlyTheReviewsOfAnAdministrator_AreRecorded()
        {
            var (course, _) = CourseWithADraft();
            course.SubmitDraft(course.TeacherID);
            var draft = course.WorkingVersion!;
            draft.ReviewedAt.Should().BeNull();

            course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, null, "no", Guid.NewGuid());
            draft.ReviewApproved.Should().BeFalse();
            draft.ReviewedAt.Should().NotBeNull();

            var direct = NewCourse();
            direct.MarkAsPublished(DateTime.UtcNow);
            direct.LiveVersion!.ReviewedAt.Should().BeNull();
        }

        [Fact]
        public void TheDetails_CanBeChanged_BeforeTheCourseIsPublished()
        {
            var course = NewCourse();
            course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, null, "no", Guid.NewGuid());
            var grade = Guid.NewGuid();

            course.UpdateDetails("New title", "New description", "new.png", "p2", "o2", grade, course.SubjectID);

            course.Title.Should().Be("New title");
            course.ThumbnailName.Should().Be("new.png");
            course.GradeID.Should().Be(grade);
        }

        [Fact]
        public void ThePrice_CanChangeAnytime()
        {
            var (course, _) = CourseWithADraft();

            course.ChangePrice(250m);
            course.Price.Amount.Should().Be(250m);

            course.ChangePrice(null);
            course.Price.Amount.Should().Be(0m);
        }
    }
}
