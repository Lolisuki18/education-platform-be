using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.ValueObject;
using Domain.Exceptions;
using Domain.EnrollmentManagement.Aggregate;
using FluentAssertions;
using System;
using System.Linq;
using Xunit;

namespace UnitTests.DomainTests.CourseManagement
{
    public class ContentMapTests
    {
        [Fact]
        public void ACopy_IsTheSameElementAsItsOriginal()
        {
            var original = Guid.NewGuid();
            var copy = Guid.NewGuid();

            var map = ContentMap.Link(new[] { (original, (Guid?)null) }, new[] { (copy, (Guid?)original) });

            map.Should().ContainKey(original).WhoseValue.Should().Be(copy);
        }

        [Fact]
        public void TwoCopiesOfTheSameOrigin_AreTheSameElement()
        {
            var origin = Guid.NewGuid();
            var second = Guid.NewGuid();
            var third = Guid.NewGuid();

            var map = ContentMap.Link(new[] { (second, (Guid?)origin) }, new[] { (third, (Guid?)origin) });

            map[second].Should().Be(third);
        }

        [Fact]
        public void WhatIsNew_OrRemoved_HasNoCounterpart()
        {
            var kept = Guid.NewGuid();
            var removed = Guid.NewGuid();
            var added = Guid.NewGuid();
            var keptCopy = Guid.NewGuid();

            var map = ContentMap.Link(
                new[] { (kept, (Guid?)null), (removed, (Guid?)null) },
                new[] { (keptCopy, (Guid?)kept), (added, (Guid?)null) });

            map.Should().HaveCount(1);
            map.Should().NotContainKey(removed);
        }

        [Fact]
        public void ACopyOfACopy_StillPointsAtTheFirstElement_SoTheLinkSurvivesAMissingMiddleVersion()
        {
            var course = new Course(Guid.NewGuid(), "T", "D", 1m, "t.png", "s", "p", "o", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow);
            var first = course.AddChapter("C", "d", 1);
            course.ReviewCourse(null, null, null, Guid.NewGuid());

            course.StartDraft(course.TeacherID);
            var second = course.ChaptersOf(course.WorkingVersion!.CourseVersionID).Single();
            course.SubmitDraft(course.TeacherID);
            course.ReviewCourse(null, null, null, Guid.NewGuid());

            course.StartDraft(course.TeacherID);
            var third = course.ChaptersOf(course.WorkingVersion!.CourseVersionID).Single();

            second.SourceChapterID.Should().Be(first.ChapterID);
            third.SourceChapterID.Should().Be(first.ChapterID);
        }

        [Fact]
        public void TwoAnswers_HaveTheSameOutcome_WhenTheKindAndTheCorrectAnswersMatch()
        {
            var a = Domain.CourseManagement.ValueObject.QuizAnswer.MultipleChoice(new[] { "x", "Y" }, new[] { "x", "Y", "z" });
            var reordered = Domain.CourseManagement.ValueObject.QuizAnswer.MultipleChoice(new[] { " y", "X " }, new[] { "other" });
            var different = Domain.CourseManagement.ValueObject.QuizAnswer.MultipleChoice(new[] { "x" }, new[] { "x", "Y" });
            var otherKind = Domain.CourseManagement.ValueObject.QuizAnswer.SingleChoice("x");

            a.SameOutcomeAs(reordered).Should().BeTrue();
            a.SameOutcomeAs(different).Should().BeFalse();
            otherKind.SameOutcomeAs(Domain.CourseManagement.ValueObject.QuizAnswer.MultipleChoice(new[] { "x" })).Should().BeFalse();
            a.SameOutcomeAs(null).Should().BeFalse();
        }

        [Fact]
        public void AnEnrollment_CannotMoveToTheVersionItAlreadyHas()
        {
            var enrollment = new Enrollment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null);
            var empty = new ContentMap(new System.Collections.Generic.Dictionary<Guid, Guid>(), new System.Collections.Generic.Dictionary<Guid, Guid>(), new System.Collections.Generic.Dictionary<Guid, Guid>());
            var version = Guid.NewGuid();
            enrollment.MoveToVersion(version, empty);

            Action again = () => enrollment.MoveToVersion(version, empty);

            enrollment.CourseVersionID.Should().Be(version);
            again.Should().Throw<DomainException>();
        }
    }
}
