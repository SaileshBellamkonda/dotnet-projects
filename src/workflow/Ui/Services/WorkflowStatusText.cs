// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>The published names of an instance's status, and how the screens show them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class WorkflowStatusText
{
	/// <summary>The status of an instance that waits to run.</summary>
	public const string PENDING = "Pending";

	/// <summary>The status of an instance that runs.</summary>
	public const string RUNNING = "Running";

	/// <summary>The status of an instance that finished.</summary>
	public const string COMPLETED = "Completed";

	/// <summary>The status of an instance that failed.</summary>
	public const string FAILED = "Failed";

	/// <summary>The status of a canceled instance.</summary>
	public const string CANCELED = "Canceled";

	/// <summary>The status of a terminated instance.</summary>
	public const string TERMINATED = "Terminated";

	/// <summary>The status of an execution that handed over to the next one.</summary>
	public const string CONTINUED_AS_NEW = "ContinuedAsNew";

	/// <summary>The status of a suspended instance.</summary>
	public const string SUSPENDED = "Suspended";

	private static readonly string[] _all = [PENDING, RUNNING, SUSPENDED, COMPLETED, FAILED, CANCELED, TERMINATED, CONTINUED_AS_NEW];

	private static readonly string[] _terminal = [COMPLETED, FAILED, CANCELED, TERMINATED];

	/// <summary>Gets every status, those of unfinished instances first.</summary>
	public static IReadOnlyList<string> All => _all;

	/// <summary>Gets the statuses of an instance that has finished for good, which are those that can be purged.</summary>
	public static IReadOnlyList<string> Terminal => _terminal;

	/// <summary>Gets whether an instance with a status has finished for good.</summary>
	/// <param name="status">The published name.</param>
	/// <returns><see langword="true"/> for a terminal status.</returns>
	public static bool IsTerminal(string status) => _terminal.Contains(status, StringComparer.Ordinal);

	/// <summary>Finds the published name of a status written in any casing.</summary>
	/// <param name="value">The text, or <see langword="null"/>.</param>
	/// <returns>The published name, or <see langword="null"/> when the text names no status.</returns>
	public static string? Parse(string? value) => Array.Find(_all, status => string.Equals(status, value, StringComparison.OrdinalIgnoreCase));

	/// <summary>Names a status.</summary>
	/// <param name="status">The published name.</param>
	/// <returns>The name to show.</returns>
	public static string Label(string status) => status == CONTINUED_AS_NEW ? "Continued as new" : status;

	/// <summary>Gets the meaning of a status, which colours it.</summary>
	/// <param name="status">The published name.</param>
	/// <returns>The tone.</returns>
	public static UiTone ColorOf(string status) => status switch
	{
		RUNNING => UiTone.Primary,
		COMPLETED => UiTone.Success,
		FAILED => UiTone.Error,
		TERMINATED => UiTone.Error,
		SUSPENDED => UiTone.Warning,
		PENDING => UiTone.Info,
		CONTINUED_AS_NEW => UiTone.Info,
		_ => UiTone.Default,
	};

	/// <summary>Gets the icon of a status, so that a status never rests on colour alone.</summary>
	/// <param name="status">The published name.</param>
	/// <returns>The icon, a key of <see cref="UiIcons"/>.</returns>
	public static string IconOf(string status) => status switch
	{
		RUNNING => UiIcons.STATUS_RUNNING,
		COMPLETED => UiIcons.STATUS_COMPLETED,
		FAILED => UiIcons.STATUS_FAILED,
		TERMINATED => UiIcons.STATUS_TERMINATED,
		CANCELED => UiIcons.STATUS_CANCELED,
		SUSPENDED => UiIcons.STATUS_SUSPENDED,
		PENDING => UiIcons.STATUS_PENDING,
		CONTINUED_AS_NEW => UiIcons.STATUS_CONTINUED_AS_NEW,
		_ => UiIcons.STATUS_UNKNOWN,
	};
}
