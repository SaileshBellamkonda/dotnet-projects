// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals.Services;

/// <summary>The published names of an approval's values, and how the screens show them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class ApprovalText
{
	/// <summary>The status of an approval that waits for its decision.</summary>
	public const string PENDING = "Pending";

	/// <summary>The status of a granted approval.</summary>
	public const string APPROVED = "Approved";

	/// <summary>The status of a refused approval.</summary>
	public const string DENIED = "Denied";

	/// <summary>The status of an approval nobody decided in time.</summary>
	public const string TIMED_OUT = "TimedOut";

	/// <summary>The status of an approval that was withdrawn, or left behind by the run that asked.</summary>
	public const string CLOSED = "Closed";

	/// <summary>How long before its expiry a pending approval is pointed out.</summary>
	private static readonly TimeSpan _expiresSoon = TimeSpan.FromHours(1);

	/// <summary>Names a status.</summary>
	/// <param name="status">The published name.</param>
	/// <returns>The name to show.</returns>
	public static string StatusLabel(string status) => status == TIMED_OUT ? "Timed out" : status;

	/// <summary>Gets the meaning of a status, which colours it.</summary>
	/// <param name="status">The published name.</param>
	/// <returns>The tone of the theme.</returns>
	public static UiTone StatusColor(string status) => status switch
	{
		PENDING => UiTone.Info,
		APPROVED => UiTone.Success,
		DENIED => UiTone.Error,
		TIMED_OUT => UiTone.Warning,
		_ => UiTone.Default,
	};

	/// <summary>Gets the icon of a status, so that a status never rests on colour alone.</summary>
	/// <param name="status">The published name.</param>
	/// <returns>The icon, a key of <see cref="UiIcons"/>.</returns>
	public static string StatusIcon(string status) => status switch
	{
		PENDING => UiIcons.APPROVAL_PENDING,
		APPROVED => UiIcons.APPROVAL_APPROVED,
		DENIED => UiIcons.APPROVAL_DENIED,
		TIMED_OUT => UiIcons.APPROVAL_TIMED_OUT,
		_ => UiIcons.APPROVAL_CANCELLED,
	};

	/// <summary>Gets whether a pending approval can no longer be decided because it expired.</summary>
	/// <param name="approval">The approval.</param>
	/// <param name="now">The current instant.</param>
	/// <returns><see langword="true"/> when the approval is still pending and the expiry has passed.</returns>
	/// <remarks>The engine ends the approval at its expiry and the API refuses a decision made after it, so none is offered.</remarks>
	public static bool HasExpired(WorkflowApprovalResponse approval, DateTimeOffset now)
		=> approval.Status == PENDING && now >= approval.ExpiresAt;

	/// <summary>Gets what to say about a pending approval that expires within the hour.</summary>
	/// <param name="approval">The approval.</param>
	/// <param name="now">The current instant.</param>
	/// <returns>The warning, or <see langword="null"/> when the approval is decided, expired or not due yet.</returns>
	public static string? ExpiryWarning(WorkflowApprovalResponse approval, DateTimeOffset now)
	{
		TimeSpan left = approval.ExpiresAt - now;

		if (approval.Status != PENDING || left <= TimeSpan.Zero || left > _expiresSoon)
		{
			return null;
		}

		return string.Create(CultureInfo.InvariantCulture, $"Expires in {Math.Ceiling(left.TotalMinutes)} min");
	}

	/// <summary>Cuts a long description for a list.</summary>
	/// <param name="description">The description.</param>
	/// <param name="length">The most characters to keep.</param>
	/// <returns>The description, or its beginning followed by an ellipsis.</returns>
	public static string Shorten(string description, int length)
	{
		if (description.Length <= length)
		{
			return description;
		}

		// Never half of a surrogate pair.
		return string.Concat(description.AsSpan(0, char.IsHighSurrogate(description[length - 1]) ? length - 1 : length), "…");
	}
}
