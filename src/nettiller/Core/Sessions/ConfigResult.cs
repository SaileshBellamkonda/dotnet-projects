// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// The outcome of sending configuration.
/// </summary>
/// <remarks>
/// <para>
/// Returned by <see cref="DeviceSession.SendConfigAsync"/> and <see cref="INetTillerClient.SendConfigAsync"/>. <see cref="Output"/> is device output and can contain
/// secrets. <see cref="Saved"/> and <see cref="Committed"/> report the steps that <see cref="ConfigOptions.SaveAfter"/> and <see cref="ConfigOptions.CommitAfter"/>
/// requested and that completed.
/// </para>
/// <para>
/// The built-in session reports a rejected line by throwing a <see cref="DeviceConfigException"/>, not through this result, so a result it returns has
/// <see cref="ErrorDetected"/> <see langword="false"/> and <see cref="ErrorLine"/> <see langword="null"/>. Those members let an <see cref="INetTillerClient"/>
/// implementation report a rejection as a value; the workflow configuration step honors it.
/// </para>
/// </remarks>
public sealed record ConfigResult
{
	/// <summary>Gets the output produced while sending configuration.</summary>
	/// <value>The output text.</value>
	public required string Output { get; init; }

	/// <summary>Gets whether the device rejected part of the configuration (error pattern matched).</summary>
	/// <value><see langword="true"/> when an error was detected.</value>
	public bool ErrorDetected { get; init; }

	/// <summary>Gets the offending command line, when known.</summary>
	/// <value>A command, or <see langword="null"/>.</value>
	public string? ErrorLine { get; init; }

	/// <summary>Gets whether the configuration was saved.</summary>
	/// <value><see langword="true"/> when a save ran successfully.</value>
	public bool Saved { get; init; }

	/// <summary>Gets whether the configuration was committed.</summary>
	/// <value><see langword="true"/> when a commit ran successfully.</value>
	public bool Committed { get; init; }

	/// <summary>Gets the wall-clock time the operation took.</summary>
	/// <value>A <see cref="TimeSpan"/>.</value>
	public TimeSpan Duration { get; init; }

	/// <summary>Gets whether the configuration was planned and not sent.</summary>
	/// <value><see langword="true"/> when <see cref="ConfigOptions.DryRun"/> was set: nothing was written,
	/// <see cref="Output"/> is empty, <see cref="Saved"/> and <see cref="Committed"/> are <see langword="false"/> and
	/// <see cref="PlannedLines"/> lists the lines that a real send would have written; <see langword="false"/>
	/// otherwise.</value>
	public bool IsDryRun { get; init; }

	/// <summary>Gets the configuration lines that a real send would have written.</summary>
	/// <value>
	/// For a dry run, the lines of the list in order, each as the write gate was asked about it (without the white space at its end and without the line terminator); the configuration-mode command, the commit and the save
	/// are not listed. <see langword="null"/> when the configuration was sent.
	/// </value>
	public IReadOnlyList<string>? PlannedLines { get; init; }
}
