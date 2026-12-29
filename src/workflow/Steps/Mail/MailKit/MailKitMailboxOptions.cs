// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>The limits of the mailbox steps of <c>AddMailKitMailboxSteps</c>, and where they may write.</summary>
/// <remarks>
/// <para>
/// Configure the options under the service key of the registration. A step also stops when the server sends more than
/// <see cref="MaxMessageBytes"/> and 4 MiB on top of it, whatever it sends.
/// </para>
/// </remarks>
public sealed class MailKitMailboxOptions
{
	/// <summary>Gets the folders an attachment may be written below.</summary>
	/// <value>Absolute paths. With none, no attachment can be saved.</value>
	public IList<string> AllowedRoots { get; } = [];

	/// <summary>Gets or sets the most UIDs a search returns.</summary>
	/// <value>From 1 to 10,000. The default is 100.</value>
	public int MaxSearchResults { get; set; } = 100;

	/// <summary>Gets or sets the most bytes of one message that are read.</summary>
	/// <value>From 1 to 256 MiB. The default is 10 MiB.</value>
	public int MaxMessageBytes { get; set; } = 10 * 1024 * 1024;

	/// <summary>Gets or sets the most characters of a body that a read returns.</summary>
	/// <value>A positive number. The default is 262,144.</value>
	/// <remarks>The body becomes part of the history of the workflow, so keep the limit low.</remarks>
	public int MaxBodyCharacters { get; set; } = 256 * 1024;

	/// <summary>Gets or sets how long one step may take.</summary>
	/// <value>A positive time span. The default is 100 seconds.</value>
	public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(100);
}
