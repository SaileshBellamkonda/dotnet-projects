// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// What the browser and the host showed at the moment a wait gave up, so that a failure of a test explains itself: where
/// the browser was, what it displayed and logged, whether the host answered at all, and how long everything had been
/// running.
/// </summary>
/// <remarks>
/// <para>
/// Collecting it costs time and talks to a browser that may be hung, so a report is only made once a wait has failed.
/// A part that could not be read says so in its place.
/// </para>
/// </remarks>
internal sealed record ShellFailureReport
{
	/// <summary>The most characters of the visible text of the page that a report carries.</summary>
	public const int MAXIMUM_BODY_LENGTH = 2000;

	/// <summary>The most lines of the console of the browser that a report carries from the start of it, which show what went wrong first.</summary>
	public const int FIRST_CONSOLE_LINES = 15;

	/// <summary>The most lines of the console of the browser that a report carries from the end of it, which show where it stands.</summary>
	public const int LAST_CONSOLE_LINES = 25;

	/// <summary>The most characters of one entry of the console that a report carries.</summary>
	public const int MAXIMUM_CONSOLE_MESSAGE_LENGTH = 400;

	/// <summary>The line that opens a report, which also tells a report from the message that carries it.</summary>
	public const string HEADING = "What the browser and the host showed when the wait gave up:";

	/// <summary>Gets how long the host had been running.</summary>
	public required TimeSpan HostRunning { get; init; }

	/// <summary>Gets how long the host took to start.</summary>
	public required TimeSpan HostStarted { get; init; }

	/// <summary>Gets how long the browser had been running.</summary>
	public required TimeSpan BrowserRunning { get; init; }

	/// <summary>Gets how long ago the browser was last told to load an address, or <see langword="null"/> when it never was.</summary>
	public TimeSpan? SinceNavigation { get; init; }

	/// <summary>Gets how many times the page was loaded again because the browser had failed to download a file of it.</summary>
	public int Reloads { get; init; }

	/// <summary>Gets how the host and the identity provider answered a client of the test process.</summary>
	public required IReadOnlyList<HostProbe> HostProbes { get; init; }

	/// <summary>Gets the address of the page.</summary>
	public required string Url { get; init; }

	/// <summary>Gets the title of the page.</summary>
	public required string Title { get; init; }

	/// <summary>Gets what the browser says about the document, the render mode marker and the framework files.</summary>
	public required string PageState { get; init; }

	/// <summary>Gets the visible text of the page.</summary>
	public required string BodyText { get; init; }

	/// <summary>Gets the entries of the console of the browser, oldest first.</summary>
	public required IReadOnlyList<ConsoleEntry> ConsoleEntries { get; init; }

	/// <summary>Writes the report as the text that follows the message of a failure.</summary>
	/// <returns>The text, starting with <see cref="HEADING"/>.</returns>
	public string Format()
	{
		StringBuilder text = new StringBuilder().AppendLine(HEADING);

		text.AppendLine(
			CultureInfo.InvariantCulture,
			$"  running: host {Show(HostRunning)} (started in {Show(HostStarted)}), browser {Show(BrowserRunning)}, {(SinceNavigation is { } since ? $"last asked to load an address {Show(since)} ago" : "never asked to load an address")}");
		text.AppendLine(CultureInfo.InvariantCulture, $"  reloads after a failed download of a file of the page: {Reloads}");
		text.AppendLine(CultureInfo.InvariantCulture, $"  url: {Url}");
		text.AppendLine(CultureInfo.InvariantCulture, $"  title: {Title}");
		text.AppendLine(CultureInfo.InvariantCulture, $"  page: {PageState}");
		text.AppendLine("  host, asked from the test process:");

		foreach (HostProbe probe in HostProbes)
		{
			text.AppendLine(CultureInfo.InvariantCulture, $"    {probe.Format()}");
		}

		// An entry that repeats, as a failed download does for every file, takes one line.
		List<(ConsoleEntry Entry, int Count)> lines = [];

		foreach (ConsoleEntry entry in ConsoleEntries)
		{
			if (lines.Count > 0 && lines[^1].Entry.HasTheTextOf(entry))
			{
				lines[^1] = (lines[^1].Entry, lines[^1].Count + 1);
			}
			else
			{
				lines.Add((entry, 1));
			}
		}

		text.AppendLine(CultureInfo.InvariantCulture, $"  console of the browser ({ConsoleEntries.Count} entries in {lines.Count} lines):");

		for (int index = 0; index < lines.Count; index++)
		{
			if (lines.Count > FIRST_CONSOLE_LINES + LAST_CONSOLE_LINES && index == FIRST_CONSOLE_LINES)
			{
				int left = lines.Count - FIRST_CONSOLE_LINES - LAST_CONSOLE_LINES;
				text.AppendLine(CultureInfo.InvariantCulture, $"    ... {left} lines left out ...");
				index += left - 1;

				continue;
			}

			(ConsoleEntry entry, int count) = lines[index];
			text.AppendLine(CultureInfo.InvariantCulture, $"    {entry.Format()}{(count > 1 ? $" (x{count})" : string.Empty)}");
		}

		string body = BodyText.Length > MAXIMUM_BODY_LENGTH ? BodyText[..MAXIMUM_BODY_LENGTH] : BodyText;
		text.AppendLine(CultureInfo.InvariantCulture, $"  visible text (the first {body.Length} of {BodyText.Length} characters):");

		foreach (string line in body.ReplaceLineEndings("\n").Split('\n'))
		{
			text.AppendLine(CultureInfo.InvariantCulture, $"    {line}");
		}

		return text.ToString().TrimEnd();
	}

	private static string Show(TimeSpan duration) => string.Create(CultureInfo.InvariantCulture, $"{duration.TotalSeconds:0.0} s");

	/// <summary>How the host or its identity provider answered one request of the test process.</summary>
	/// <param name="Address">The address that was asked for.</param>
	/// <param name="Outcome">The status of the answer, or why there was none.</param>
	/// <param name="Took">How long it took to get the answer or to give up.</param>
	internal sealed record HostProbe(string Address, string Outcome, TimeSpan Took)
	{
		/// <summary>Writes the answer as one line.</summary>
		/// <returns>The line.</returns>
		public string Format() => string.Create(CultureInfo.InvariantCulture, $"GET {Address} -> {Outcome} in {Took.TotalMilliseconds:0} ms");
	}

	/// <summary>One entry of the console of the browser.</summary>
	/// <param name="Level">The severity.</param>
	/// <param name="Message">The message.</param>
	/// <param name="At">How long after the browser started the entry was made, or <see langword="null"/> when that is not known.</param>
	internal sealed record ConsoleEntry(string Level, string Message, TimeSpan? At = null)
	{
		// The framework files and the static files of the packages, which a page cannot do without.
		private static readonly string[] _pageFilePaths = ["/_framework/", "/_content/"];

		/// <summary>Writes the entry as one line, with a message that is cut short when it is long.</summary>
		/// <returns>The line.</returns>
		public string Format()
		{
			string message = Message.ReplaceLineEndings(" ");
			string at = At is { } time ? string.Create(CultureInfo.InvariantCulture, $" +{time.TotalSeconds:0.0} s") : string.Empty;

			return $"[{Level}{at}] {(message.Length > MAXIMUM_CONSOLE_MESSAGE_LENGTH ? $"{message[..MAXIMUM_CONSOLE_MESSAGE_LENGTH]}..." : message)}";
		}

		/// <summary>
		/// Gets whether the browser reports that the download of a file of the framework or of a package from an address
		/// failed in its network stack, which is not the status of a server.
		/// </summary>
		/// <param name="origin">The scheme, host and port of the address, without a trailing slash.</param>
		/// <returns><see langword="true"/> when the message names such a file of <paramref name="origin"/> and a <c>net::ERR_</c> error.</returns>
		/// <remarks>
		/// Calls to an API and the requests that a test blocks on purpose are not files of the page, and a download that the
		/// page itself cancelled, as it does when it is left, is no failure.
		/// </remarks>
		public bool IsFailedDownloadFrom(string origin)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(origin);

			return Message.Contains("Failed to load resource: net::ERR_", StringComparison.Ordinal)
				&& !Message.Contains("net::ERR_ABORTED", StringComparison.Ordinal)
				&& _pageFilePaths.Any(path => Message.StartsWith(origin + path, StringComparison.Ordinal));
		}

		/// <summary>Gets whether another entry says the same, whenever it was made.</summary>
		/// <param name="other">The other entry.</param>
		/// <returns><see langword="true"/> when severity and message are equal.</returns>
		public bool HasTheTextOf(ConsoleEntry other)
		{
			ArgumentNullException.ThrowIfNull(other);

			return string.Equals(Level, other.Level, StringComparison.Ordinal) && string.Equals(Message, other.Message, StringComparison.Ordinal);
		}
	}
}
