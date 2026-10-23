// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Guards;

/// <summary>
/// A scan of the sources of <c>NetTiller.Core</c> that keeps the writes of a session on the one path that decides whose text it is: only the session context calls <c>WriteAsync</c> on a transport that it holds, only the members that
/// receive text from a caller name the origin of a caller, and the members that hand the raw transport to other code are the ones listed here.
/// </summary>
/// <remarks>
/// <para>
/// The scan reads text, comment lines excluded, so it judges the shape of each call and not its data flow: a write through a receiver that is not named like a transport is not seen, which is why the members that hand the raw
/// transport out are listed too. It covers the sources of <c>NetTiller.Core</c> only. Every check is also run against a source that breaks the rule, so the scan itself is shown to fail, and against the real sources, which
/// show that it still sees the writes it is meant to judge.
/// </para>
/// <para>
/// <b>What the scan does not close.</b> A capability provider is handed the transport (<c>DeviceCapabilityContext.DeviceTransport</c>) and opens channels on the connection behind it, and a file transfer works on the transport of
/// its own connection. What such a channel carries is not written by the session context, so it has no origin, no transcript line and no place in the classification of the session. The list of the members that hand the transport
/// out makes these paths visible and keeps a new one from appearing unseen; whether a rule on the text of a caller has to cover them is a separate decision. The request of an upload is judged by the client where it enters, as a write of its own
/// kind, but the bytes that its channel carries still are not, and the capability channels stay listed here.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SessionWriteSourceScanTests
{
	private const string CONTEXT_FILE = "Engine/SessionContext.cs";

	/// <summary>The files that declare a member of type <c>IDeviceTransport</c> named like the transport of a session, and so hand the raw transport to other code: the capability contexts, the lease facilities, the file connection and the transfer entry of the session.</summary>
	private static readonly string[] _transportHandOuts =
	[
		"Capabilities/DeviceCapabilityContext.cs",
		"Capabilities/LeaseCapabilities.cs",
		"Capabilities/LeaseCapabilityContext.cs",
		"Capabilities/SessionCapabilityContext.cs",
		"Capabilities/TransportCapabilityContext.cs",
		"Files/DeviceFileConnection.cs",
		"Sessions/DeviceSession.Transfer.cs",
	];

	/// <summary>The files that receive text from a caller and so name <c>WriteOrigin.Caller</c>.</summary>
	private static readonly string[] _callerTextFiles = ["Sessions/DeviceSession.Commands.cs", "Sessions/DeviceSession.Config.cs", "Sessions/DeviceSession.Io.cs"];

	[GeneratedRegex(@"\b\w*[Tt]ransport\w*\s*[?!]?\s*\.\s*WriteAsync\s*\(", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex TransportWritePattern();

	[GeneratedRegex(@"\bIDeviceTransport\s+(?:DeviceTransport|Transport)\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex TransportMemberPattern();

	[GeneratedRegex(@"\bWriteOrigin\s*\.\s*Caller\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex CallerOriginPattern();

	private static IEnumerable<(string Relative, string Text)> Sources()
	{
		string root = ContractSources.ProductDirectory;
		string[] skipped = ["obj", "bin"];
		foreach (string path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
		{
			string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
			if (relative.Split('/').Any(segment => skipped.Contains(segment, StringComparer.Ordinal)))
			{
				continue;
			}

			yield return (relative, File.ReadAllText(path));
		}
	}

	// Comment lines (documentation comments included) are not code: a remark that names a call must not trip the scan.
	private static string CodeOf(string text) =>
		string.Join('\n', text.Split('\n').Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

	/// <summary>Finds the files other than the session context that write to a transport.</summary>
	/// <param name="sources">The files, each with its path below the sources of the product and its text.</param>
	/// <returns>The paths of the files that call <c>WriteAsync</c> on a transport, in order.</returns>
	private static IReadOnlyList<string> TransportWritersOutsideTheContext(IEnumerable<(string Relative, string Text)> sources) =>
		[.. sources.Where(static source => source.Relative != CONTEXT_FILE && TransportWritePattern().IsMatch(CodeOf(source.Text))).Select(static source => source.Relative).Order(StringComparer.Ordinal)];

	/// <summary>Finds the files that declare a member through which the raw transport of a session or a connection is handed to other code.</summary>
	/// <param name="sources">The files, each with its path below the sources of the product and its text.</param>
	/// <returns>The paths of the files that declare a member of type <c>IDeviceTransport</c> named <c>Transport</c> or <c>DeviceTransport</c>, in order.</returns>
	private static IReadOnlyList<string> FilesHandingOutTheTransport(IEnumerable<(string Relative, string Text)> sources) =>
		[.. sources.Where(static source => TransportMemberPattern().IsMatch(CodeOf(source.Text))).Select(static source => source.Relative).Order(StringComparer.Ordinal)];

	/// <summary>Finds the files that name the origin of a caller.</summary>
	/// <param name="sources">The files, each with its path below the sources of the product and its text.</param>
	/// <returns>The paths of the files that name <c>WriteOrigin.Caller</c>, in order.</returns>
	private static IReadOnlyList<string> FilesNamingCallerOrigin(IEnumerable<(string Relative, string Text)> sources) =>
		[.. sources.Where(static source => CallerOriginPattern().IsMatch(CodeOf(source.Text))).Select(static source => source.Relative).Order(StringComparer.Ordinal)];

	/// <summary>
	/// Verifies that no code of <c>NetTiller.Core</c> calls <c>WriteAsync</c> on a receiver named like a transport except the session context, the one place that knows whose text a write carries.
	/// </summary>
	[Fact]
	public void TransportWrites_AreMadeOnlyByTheSessionContext()
	{
		// Arrange and Act
		IReadOnlyList<string> offenders = TransportWritersOutsideTheContext(Sources());

		// Assert
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies that the scan sees what it is meant to judge: the session context calls <c>WriteAsync</c> on the transport in each of its write paths (text and secret, with and without a transcript), so a pattern that
	/// stopped matching would not pass for a clean tree.
	/// </summary>
	[Fact]
	public void Scan_FindsTheTransportWritesOfTheSessionContext()
	{
		// Arrange
		string context = CodeOf(Sources().Single(static source => source.Relative == CONTEXT_FILE).Text);

		// Act
		int hits = TransportWritePattern().Count(context);

		// Assert
		Assert.True(hits >= 4, $"The session context writes to the transport in four places, and the scan found {hits}.");
	}

	/// <summary>
	/// Verifies that the scan fails for a write to a transport outside the session context: a call in a session file, a call that breaks the line before the member, a call through a property, and a nullable receiver
	/// are reported, while the session context, a comment that names the call, and a reference in documentation are not.
	/// </summary>
	[Fact]
	public void Scan_WithWritesOutsideTheContext_ReportsThem()
	{
		// Arrange
		(string Relative, string Text)[] sources =
		[
			("Engine/SessionContext.cs", "return _transport.WriteAsync(text, cancellationToken);"),
			("Sessions/DeviceSession.Io.cs", "await _transport.WriteAsync(data, cancellationToken).ConfigureAwait(false);"),
			("Sessions/DeviceSession.Echo.cs", "await _transport\r\n\t.WriteAsync(data, cancellationToken);"),
			("Files/FileTransferService.cs", "await session.Transport.WriteAsync(data, cancellationToken);"),
			("Detection/Probe.cs", "await transport?.WriteAsync(data, cancellationToken);"),
			("Sessions/DeviceSession.Close.cs", "// the session never calls _transport.WriteAsync(text, token) itself\r\n/// <see cref=\"IDeviceTransport.WriteAsync(string, CancellationToken)\"/>"),
			("Sessions/DeviceSession.Lease.cs", "await _context.WriteRawAsync(text, WriteOrigin.Engine, cancellationToken);"),
		];

		// Act
		IReadOnlyList<string> offenders = TransportWritersOutsideTheContext(sources);

		// Assert
		Assert.Equal(["Detection/Probe.cs", "Files/FileTransferService.cs", "Sessions/DeviceSession.Echo.cs", "Sessions/DeviceSession.Io.cs"], offenders);
	}

	/// <summary>
	/// Verifies that the origin of a caller is named only by the files that receive text from a caller (the raw write, the commands, the configuration lines and the retrieval whose command the caller names), so the engine's
	/// own writes cannot be passed off as a caller's, and a new member that takes text from a caller has to be added here on purpose. The list must match exactly, so it cannot go stale.
	/// </summary>
	[Fact]
	public void CallerOrigin_IsNamedOnlyByTheFilesThatReceiveCallerText()
	{
		// Arrange and Act
		IReadOnlyList<string> files = FilesNamingCallerOrigin(Sources());

		// Assert
		Assert.Equal(_callerTextFiles, files);
	}

	/// <summary>
	/// Verifies that the check fails for a file that names the origin of a caller without being on the list, and ignores a comment that names it.
	/// </summary>
	[Fact]
	public void CallerOriginScan_WithAnUnlistedFile_ReportsIt()
	{
		// Arrange
		(string Relative, string Text)[] sources =
		[
			("Sessions/DeviceSession.Io.cs", "await _context.WriteRawAsync(data, WriteOrigin.Caller, token);"),
			("Sessions/DeviceSession.Interruptions.cs", "await _context.WriteRawAsync(answer, WriteOrigin . Caller, token);"),
			("Sessions/ProbeChannel.cs", "// passes WriteOrigin.Caller for nothing\r\ncontext.WriteRawAsync(text, WriteOrigin.Engine, token);"),
		];

		// Act
		IReadOnlyList<string> files = FilesNamingCallerOrigin(sources);

		// Assert
		Assert.Equal(["Sessions/DeviceSession.Interruptions.cs", "Sessions/DeviceSession.Io.cs"], files);
	}


	/// <summary>
	/// Verifies that the raw transport is handed to other code only by the members this scan lists: the capability contexts that give it to a provider, the lease facilities, the file connection and the transfer entry of the
	/// session. These are the paths on which text reaches the device without passing the session context, so a new one has to be added here on purpose, and seen. The list must match exactly, so it cannot go stale.
	/// </summary>
	[Fact]
	public void RawTransport_IsHandedOutOnlyByTheKnownMembers()
	{
		// Arrange and Act
		IReadOnlyList<string> files = FilesHandingOutTheTransport(Sources());

		// Assert
		Assert.Equal(_transportHandOuts, files);
	}

	/// <summary>
	/// Verifies that the check fails for a file that hands out a transport without being on the list, and ignores a comment and an unrelated member.
	/// </summary>
	[Fact]
	public void TransportMemberScan_WithAnUnlistedFile_ReportsIt()
	{
		// Arrange
		(string Relative, string Text)[] sources =
		[
			("Sessions/DeviceSession.Echo.cs", "internal IDeviceTransport Transport => _transport;"),
			("Capabilities/Other.cs", "public override IDeviceTransport DeviceTransport { get; } = transport;"),
			("Sessions/DeviceSession.Close.cs", "// internal IDeviceTransport Transport => _transport;"),
			("Sessions/DeviceSession.Lease.cs", "private readonly IDeviceTransport _transport;"),
		];

		// Act
		IReadOnlyList<string> files = FilesHandingOutTheTransport(sources);

		// Assert
		Assert.Equal(["Capabilities/Other.cs", "Sessions/DeviceSession.Echo.cs"], files);
	}
}
