namespace Application.Options
{
    /// <summary>When a student may ask for their money back (section <c>Refunds</c>).</summary>
    public class RefundOptions
    {
        public const string SectionName = "Refunds";

        /// <summary>How many days after paying a refund can be asked for.</summary>
        public int WindowDays { get; set; } = 7;

        /// <summary>The most of the course (percent of lessons) the student may have finished and still ask.</summary>
        public decimal MaxCompletionPercent { get; set; } = 20;
    }
}
