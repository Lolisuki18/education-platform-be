namespace Domain.CourseManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum QuizType
    {
        SingleChoice = 1,
        MultipleChoice = 2,
        TrueFalse = 3,
    }
}

