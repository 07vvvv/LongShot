namespace LongShot;

public sealed record CheckResult(CheckSeverity Severity, string Message)
{
	public bool CanProceed => Severity != CheckSeverity.Reject;
}
