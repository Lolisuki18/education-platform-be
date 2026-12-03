using System.Diagnostics.Metrics;
using System.Reflection;
using System.Text.RegularExpressions;
using Application.Common;
using FluentAssertions;
using Xunit;

namespace UnitTests.Application
{
    /// <summary>
    /// The dashboard and the alert rules name metrics as text. If a counter is renamed or removed in code, an alert would
    /// silently never fire again; these tests fail instead.
    /// </summary>
    public class MonitoringContractTests
    {
        private static string MonitoringDirectory()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "deploy", "monitoring")))
                directory = directory.Parent;

            return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("deploy/monitoring not found"), "deploy", "monitoring");
        }

        /// <summary>"education.auth.lockouts" is exported to Prometheus as "education_auth_lockouts_total".</summary>
        private static HashSet<string> ExportedCounterNames() =>
            typeof(PlatformMetrics)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.FieldType == typeof(Counter<long>))
                .Select(f => ((Counter<long>)f.GetValue(null)!).Name.Replace('.', '_') + "_total")
                .ToHashSet();

        private static IEnumerable<string> EducationMetricsUsedIn(string file) =>
            Regex.Matches(File.ReadAllText(Path.Combine(MonitoringDirectory(), file)), @"education_[a-z0-9_]+")
                .Select(m => m.Value)
                .Distinct();

        [Theory]
        [InlineData("prometheus-alerts.yml")]
        [InlineData("grafana-dashboard.json")]
        public void EveryBusinessMetricInTheMonitoringFiles_IsACounterThatTheCodeExports(string file)
        {
            var exported = ExportedCounterNames();

            EducationMetricsUsedIn(file).Should().OnlyContain(name => exported.Contains(name),
                $"{file} must only reference counters declared in PlatformMetrics");
        }

        [Fact]
        public void EveryCounterTheCodeExports_IsOnTheDashboard()
        {
            var onDashboard = EducationMetricsUsedIn("grafana-dashboard.json").ToHashSet();

            ExportedCounterNames().Should().OnlyContain(name => onDashboard.Contains(name),
                "a counter nobody can see is not worth having; add a panel for it");
        }

        [Theory]
        [InlineData("education_payments_webhooks_total")]
        [InlineData("education_payments_duplicates_total")]
        [InlineData("education_auth_lockouts_total")]
        [InlineData("education_auth_refresh_token_replays_total")]
        public void TheSecurityAndPaymentCounters_HaveAnAlert(string metric)
        {
            EducationMetricsUsedIn("prometheus-alerts.yml").Should().Contain(metric);
        }
    }
}
