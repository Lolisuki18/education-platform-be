using System.Security.Cryptography;
using Domain.Exceptions;

namespace Domain.EnrollmentManagement.Aggregate
{
    /// <summary>
    /// Proof that a student finished a course. It is issued once per enrollment and stays valid whatever happens to the
    /// progress afterwards (for example when a new version of the course adds lessons). Anybody who holds the
    /// <see cref="Code"/> can check it.
    /// </summary>
    public class Certificate
    {
        // No 0/O/1/I: the code is read out and typed by people
        private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public Guid CertificateID { get; private set; }
        public string Code { get; private set; }
        public Guid EnrollmentID { get; private set; }
        public Guid StudentID { get; private set; }
        public Guid CourseID { get; private set; }
        public DateTime IssuedAt { get; private set; }

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected Certificate() { }
#pragma warning restore CS8618

        public Certificate(Guid certificateId, Guid enrollmentId, Guid studentId, Guid courseId, DateTime? issuedAt = null)
        {
            if (enrollmentId == Guid.Empty || studentId == Guid.Empty || courseId == Guid.Empty)
                throw new DomainException("A certificate needs an enrollment, a student and a course");

            CertificateID = certificateId;
            EnrollmentID = enrollmentId;
            StudentID = studentId;
            CourseID = courseId;
            IssuedAt = issuedAt ?? DateTime.UtcNow;
            Code = NewCode();
        }

        /// <summary>A random code like <c>EP-7K3Q-XM29-HD4B</c> (60 bits: it cannot be guessed).</summary>
        public static string NewCode()
        {
            var chars = new char[12];
            for (var i = 0; i < chars.Length; i++)
                chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];

            var s = new string(chars);
            return $"EP-{s[..4]}-{s[4..8]}-{s[8..]}";
        }
    }
}
