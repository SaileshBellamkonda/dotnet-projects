// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Reads the active window of a session into a <see cref="SapGuiScreenCapture"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every part is read on its own, so that one failing call does not lose the rest. The recorder reads through the raw dispatcher; its own failures never start another capture.
/// </para>
/// </remarks>
internal static class SapGuiScreenRecorder
{
	// A table control lists every visible cell; the limit keeps a capture of a wide one readable.
	private const int MAX_COMPONENTS = 1000;

	internal static SapGuiScreenCapture Capture(SapGuiSession session, object sessionObject)
	{
		SapGuiFailureCaptureOptions options = session.Context.Options.FailureCapture;
		IComDispatcher dispatcher = session.Context.Dispatcher;
		DateTimeOffset capturedAt = session.Context.TimeProvider.GetUtcNow();
		List<string> errors = [];

		SapGuiSessionInfo? info = Attempt(errors, "session information", () => session.Info, null);
		SapGuiStatusMessage? status = Attempt(errors, "status bar", () => session.StatusBar, null);
		object? window = Attempt(errors, "active window", () => dispatcher.GetProperty(sessionObject, SapGuiMembers.ACTIVE_WINDOW), null);

		string title = string.Empty;
		string popupText = string.Empty;
		byte[] screenshot = [];
		List<SapGuiScreenComponent> components = [];
		if (window is not null)
		{
			try
			{
				title = Attempt(errors, "window title", () => dispatcher.GetString(window, SapGuiMembers.TEXT), string.Empty);
				SapGuiComponentType type = Attempt(errors, "window type", () => SapGuiComponentFactory.ReadType(dispatcher, window), SapGuiComponentType.Unknown);
				if (type is SapGuiComponentType.ModalWindow)
				{
					popupText = Attempt(errors, "popup text", () => new SapGuiPopup(session, window, type).Message, string.Empty);
				}

				if (options.IncludeScreenshot)
				{
					screenshot = Attempt(errors, "screenshot", () => new SapGuiWindow(session, window, type).HardCopy(), []);
				}

				if (options.IncludeScreenDetails)
				{
					Collect(dispatcher, window, options.IncludeFieldValues, components, errors);
				}
			}
			finally
			{
				dispatcher.Release(window);
			}
		}

		SapGuiScreenCapture capture = new()
		{
			CapturedAt = capturedAt,
			SessionInfo = info,
			StatusMessage = status,
			WindowTitle = title,
			PopupText = popupText,
			Screenshot = screenshot,
			Components = components,
			Errors = errors,
		};

		return string.IsNullOrWhiteSpace(options.Directory) ? capture : Save(capture, options.Directory, screenshot, errors);
	}

	private static void Collect(IComDispatcher dispatcher, object container, bool includeValues, List<SapGuiScreenComponent> found, List<string> errors)
	{
		List<object> children = Attempt(errors, "controls", () => dispatcher.GetChildren(container), []);
		try
		{
			foreach (object child in children)
			{
				if (found.Count >= MAX_COMPONENTS)
				{
					return;
				}

				bool isContainer = Attempt(errors, "control", () => Read(dispatcher, child, includeValues, found), false);
				if (isContainer)
				{
					Collect(dispatcher, child, includeValues, found, errors);
				}
			}
		}
		finally
		{
			dispatcher.ReleaseAll(children);
		}
	}

	// Adds one control and returns whether it has controls of its own.
	private static bool Read(IComDispatcher dispatcher, object component, bool includeValues, List<SapGuiScreenComponent> found)
	{
		SapGuiComponentType type = SapGuiComponentFactory.ReadType(dispatcher, component);
		bool holdsValue = type is SapGuiComponentType.TextField or SapGuiComponentType.CTextField or SapGuiComponentType.ComboBox or SapGuiComponentType.OkCodeField or SapGuiComponentType.Shell;
		bool read = type != SapGuiComponentType.PasswordField && (includeValues || !holdsValue);

		found.Add(new SapGuiScreenComponent(
			dispatcher.GetString(component, SapGuiMembers.ID),
			type,
			Optional(() => dispatcher.GetString(component, SapGuiMembers.NAME), string.Empty),
			read ? Optional(() => dispatcher.GetString(component, SapGuiMembers.TEXT), string.Empty) : string.Empty,
			Optional(() => dispatcher.GetBoolean(component, SapGuiMembers.CHANGEABLE), false)));

		return Optional(() => dispatcher.GetBoolean(component, SapGuiMembers.CONTAINER_TYPE), false);
	}

	// Not every kind of control has every property, which is no fault of the capture.
	private static T Optional<T>(Func<T> read, T fallback)
	{
		try
		{
			return read();
		}
		catch (SapGuiException)
		{
			return fallback;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A capture must not replace the failure that it describes.")]
	private static T Attempt<T>(List<string> errors, string part, Func<T> read, T fallback)
	{
		try
		{
			return read();
		}
		catch (Exception ex)
		{
			string error = $"The {part} could not be read: {ex.Message}";
			if (!errors.Contains(error))
			{
				errors.Add(error);
			}

			return fallback;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A capture must not replace the failure that it describes.")]
	private static SapGuiScreenCapture Save(SapGuiScreenCapture capture, string directory, byte[] screenshot, List<string> errors)
	{
		string? screenshotPath = null;
		string? detailsPath = null;
		try
		{
			System.IO.Directory.CreateDirectory(directory);
			string name = string.Create(CultureInfo.InvariantCulture, $"sapgui-{capture.CapturedAt:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}");
			if (screenshot.Length > 0)
			{
				screenshotPath = Path.Combine(directory, name + ".png");
				File.WriteAllBytes(screenshotPath, screenshot);
			}

			detailsPath = Path.Combine(directory, name + ".json");
			using FileStream file = File.Create(detailsPath);
			WriteDetails(capture, file);
		}
		catch (Exception ex)
		{
			errors.Add($"The capture could not be written to '{directory}': {ex.Message}");
		}

		return new SapGuiScreenCapture
		{
			CapturedAt = capture.CapturedAt,
			SessionInfo = capture.SessionInfo,
			StatusMessage = capture.StatusMessage,
			WindowTitle = capture.WindowTitle,
			PopupText = capture.PopupText,
			Screenshot = capture.Screenshot,
			Components = capture.Components,
			Errors = errors,
			ScreenshotPath = screenshotPath,
			DetailsPath = detailsPath,
		};
	}

	private static void WriteDetails(SapGuiScreenCapture capture, Stream target)
	{
		using Utf8JsonWriter json = new(target, new JsonWriterOptions { Indented = true });
		json.WriteStartObject();
		json.WriteString("capturedAt", capture.CapturedAt);
		json.WriteString("window", capture.WindowTitle);
		json.WriteString("popup", capture.PopupText);
		json.WriteString("system", capture.SessionInfo?.SystemName);
		json.WriteString("client", capture.SessionInfo?.Client);
		json.WriteString("user", capture.SessionInfo?.User);
		json.WriteString("transaction", capture.SessionInfo?.Transaction);
		json.WriteString("program", capture.SessionInfo?.Program);
		json.WriteString("screen", capture.SessionInfo?.ScreenNumber.ToString(CultureInfo.InvariantCulture));
		json.WriteString("statusType", capture.StatusMessage?.Type.ToString());
		json.WriteString("statusText", capture.StatusMessage?.Text);
		json.WriteStartArray("controls");
		foreach (SapGuiScreenComponent component in capture.Components)
		{
			json.WriteStartObject();
			json.WriteString("id", component.Id);
			json.WriteString("type", component.Type.ToString());
			json.WriteString("name", component.Name);
			json.WriteString("text", component.Text);
			json.WriteBoolean("changeable", component.IsChangeable);
			json.WriteEndObject();
		}

		json.WriteEndArray();
		json.WriteStartArray("errors");
		foreach (string error in capture.Errors)
		{
			json.WriteStringValue(error);
		}

		json.WriteEndArray();
		json.WriteEndObject();
	}
}
