using System.Collections.Generic;
using Application.Common;
using Application.Results;
using FluentAssertions;
using Xunit;

namespace UnitTests.Application.Common
{
    public class QuizAnswerRedactionTests
    {
        private static QuizDTO Quiz() => new() { Answer = new QuizAnswerDTO { CorrectAnswers = new List<string> { "secret" } } };

        private static ChapterDTO ChapterWithQuiz(QuizDTO quiz) => new()
        {
            Lessons = new List<LessonDTO> { new() { Quizzes = new List<QuizDTO> { quiz } } }
        };

        [Fact]
        public void TheQuizzesOfTheCourseItself_AreHidden()
        {
            var quiz = Quiz();
            var enrollment = new EnrollmentDetailDTO { Course = new CourseDetailDTO { Chapters = new List<ChapterDTO> { ChapterWithQuiz(quiz) } } };

            enrollment.HideCorrectAnswers();

            quiz.Answer.CorrectAnswers.Should().BeEmpty();
        }

        [Fact]
        public void TheCopiesInsideTheProgress_AreHiddenToo()
        {
            var chapterQuiz = Quiz();
            var lessonQuiz = Quiz();
            var progressQuiz = Quiz();
            var enrollment = new EnrollmentDetailDTO
            {
                CourseProgress = new CourseProgressDTO
                {
                    ChapterProgresses = new List<ChapterProgressDTO>
                    {
                        new()
                        {
                            Chapter = ChapterWithQuiz(chapterQuiz),
                            LessonProgresses = new List<LessonProgressDTO>
                            {
                                new()
                                {
                                    Lesson = new LessonDTO { Quizzes = new List<QuizDTO> { lessonQuiz } },
                                    QuizProgresses = new List<QuizProgressDTO> { new() { Quiz = progressQuiz } }
                                }
                            }
                        }
                    }
                }
            };

            enrollment.HideCorrectAnswers();

            chapterQuiz.Answer.CorrectAnswers.Should().BeEmpty();
            lessonQuiz.Answer.CorrectAnswers.Should().BeEmpty();
            progressQuiz.Answer.CorrectAnswers.Should().BeEmpty();
        }

        [Fact]
        public void TheQuestionAndTheOptions_StayVisible()
        {
            var quiz = Quiz();
            quiz.Question = "2 + 2 = ?";
            quiz.Answer.Options = new List<string> { "3", "4" };
            var enrollment = new EnrollmentDetailDTO { Course = new CourseDetailDTO { Chapters = new List<ChapterDTO> { ChapterWithQuiz(quiz) } } };

            enrollment.HideCorrectAnswers();

            quiz.Question.Should().Be("2 + 2 = ?");
            quiz.Answer.Options.Should().Equal("3", "4");
        }

        [Fact]
        public void MissingPieces_DoNotBreakIt()
        {
            var enrollment = new EnrollmentDetailDTO { Course = null!, CourseProgress = null! };

            var act = () => enrollment.HideCorrectAnswers();

            act.Should().NotThrow();
        }
    }
}
