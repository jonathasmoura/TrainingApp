namespace TraininApp.API.HealthChecks
{
	public sealed class OutboxHealthOptions
	{
		public const string SectionName = "HealthChecks:Outbox";

		public int MaxStalePendingCount { get; set; } = 50;
		public int MaxPendingAgeMinutes { get; set; } = 10;
		public int MaxDeadLetterWarningCount { get; set; } = 0;
		public int ProbeTimeoutSeconds { get; set; } = 3;
	}
}
