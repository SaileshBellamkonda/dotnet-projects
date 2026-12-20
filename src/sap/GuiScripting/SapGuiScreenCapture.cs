// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// What the active window of a session showed at one moment.
/// </summary>
/// <remarks>
/// <para>
/// Capturing never raises an exception of its own: what could not be read is left out and named in <see cref="Errors"/>.
/// </para>
/// </remarks>
public sealed class SapGuiScreenCapture
{
	/// <summary>Gets when the capture was taken.</summary>
	/// <value>The time in UTC.</value>
	public required DateTimeOffset CapturedAt { get; init; }

	/// <summary>Gets the session information: system, client, user, transaction and screen.</summary>
	/// <value>The information, or <see langword="null"/> when it could not be read.</value>
	public SapGuiSessionInfo? SessionInfo { get; init; }

	/// <summary>Gets the title of the active window.</summary>
	/// <value>The title, or an empty string.</value>
	public string WindowTitle { get; init; } = string.Empty;

	/// <summary>Gets the message text of the active popup.</summary>
	/// <value>The text, or an empty string when no popup was open or it shows none; its fields are then in <see cref="Components"/>.</value>
	public string PopupText { get; init; } = string.Empty;

	/// <summary>Gets the status bar message.</summary>
	/// <value>The message, or <see langword="null"/> when it could not be read.</value>
	public SapGuiStatusMessage? StatusMessage { get; init; }

	/// <summary>Gets the PNG image of the active window.</summary>
	/// <value>The image; empty when screenshots are off or the image could not be taken.</value>
	public ReadOnlyMemory<byte> Screenshot { get; init; }

	/// <summary>Gets the controls of the active window.</summary>
	/// <value>The controls in screen order; empty when screen details are off. Grid and tree content is not listed.</value>
	public IReadOnlyList<SapGuiScreenComponent> Components { get; init; } = [];

	/// <summary>Gets the file that holds the image.</summary>
	/// <value>The path, or <see langword="null"/> when no file was written.</value>
	public string? ScreenshotPath { get; init; }

	/// <summary>Gets the JSON file that holds everything but the image.</summary>
	/// <value>The path, or <see langword="null"/> when no file was written.</value>
	public string? DetailsPath { get; init; }

	/// <summary>Gets what could not be captured.</summary>
	/// <value>One line for each part that failed; empty when the capture is complete.</value>
	public IReadOnlyList<string> Errors { get; init; } = [];

	/// <summary>Returns the screen details as text, without the image.</summary>
	/// <returns>The window, the status bar and one line for each control.</returns>
	public override string ToString()
	{
		System.Text.StringBuilder text = new();
		text.Append(CultureInfo.InvariantCulture, $"Window '{WindowTitle}'; transaction {SessionInfo?.Transaction}; program {SessionInfo?.Program} {SessionInfo?.ScreenNumber}");
		if (PopupText.Length > 0)
		{
			text.AppendLine().Append("Popup: ").Append(PopupText);
		}

		if (StatusMessage is { Text.Length: > 0 })
		{
			text.AppendLine().Append(CultureInfo.InvariantCulture, $"Status {StatusMessage.Type}: {StatusMessage.Text}");
		}

		foreach (SapGuiScreenComponent component in Components)
		{
			text.AppendLine().Append(CultureInfo.InvariantCulture, $"  {component.Type} {component.Id} '{component.Text}'");
		}

		return text.ToString();
	}
}
