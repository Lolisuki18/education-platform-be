using System;
using Domain.IdentityManagement.Aggregate;
using Domain.IdentityManagement.Enum;
using FluentAssertions;
using Xunit;

namespace UnitTests.DomainTests.IdentityManagement
{
    public class UserEmailTests
    {
        [Fact]
        public void TheEmailAddress_IsStoredInLowerCaseWithoutSpaces()
        {
            var user = new User(Guid.NewGuid(), "  Person@Example.COM ", "Password123!", "0123456789", "Person", null, Role.Student, DateTime.UtcNow);

            user.Email.Should().Be("person@example.com");
        }
    }
}
