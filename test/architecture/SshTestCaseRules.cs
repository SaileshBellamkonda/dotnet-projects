// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The rules that tie the SSH test-case documents to the SSH tests, on top of <see cref="TestCaseRules"/>.
/// </summary>
/// <remarks>
/// <para>
/// The documents are in <c>docs/dev/ssh/test-cases/</c>. Their shape and their link with the tests are those of
/// <see cref="TestCaseRules"/>.
/// </para>
/// <para>
/// A new test project needs a test before any case exists. Its file is listed in <see cref="ScaffoldTestFiles"/> with the
/// full repository path, and one test of it needs no case. A listed file exists and names no case.
/// </para>
/// <para>
/// The tests under a folder of <see cref="ExemptFolders"/> need no case. A case one of them does name must still exist.
/// </para>
/// </remarks>
internal static partial class SshTestCaseRules
{
	/// <summary>The folder of the test-case documents.</summary>
	public const string CASE_FOLDER = "docs/dev/ssh/test-cases";

	private const string RULE = "test case";

	/// <summary>
	/// The folders whose tests need no case, as repository paths that end in a slash.
	/// </summary>
	public static readonly ImmutableArray<string> ExemptFolders =
	[
		// Black-box tests against OpenSSH in a container. Each says in its comments what it proves, and no test-case
		// documents are written for them, so there is no case to name.
		SshRepositoryFiles.TEST_FOLDER + "/Interop/",

		// Seeded mutation of the input of every parser. Each class says in its comments which input it mutates, and no
		// test-case documents are written for them.
		SshRepositoryFiles.TEST_FOLDER + "/Fuzz/",

		// The tests of the BouncyCastle package have no test-case documents: each class says in its comments what it proves
		// and where its expectations come from.
		SshRepositoryFiles.TEST_FOLDER + "/Algorithms/BouncyCastle/",
	];

	/// <summary>
	/// The test files of which one test needs no case: full repository paths, for example of the first test of a new test
	/// project. Remove an entry when its file is replaced by tests of cases.
	/// </summary>
	public static readonly ImmutableArray<string> ScaffoldTestFiles =
	[
		"test/ssh/Abstractions/ScaffoldTests.cs",
		"test/ssh/Agent/ScaffoldTests.cs",
		"test/ssh/Authentication/Gssapi/ScaffoldTests.cs",
		"test/ssh/Certificates/X509/ScaffoldTests.cs",
		"test/ssh/PublicKeys/ScaffoldTests.cs",
		"test/ssh/HostKeys/Dns/ScaffoldTests.cs",
		"test/ssh/Signers/CertificateStore/ScaffoldTests.cs",
		"test/ssh/Signers/Pkcs11/ScaffoldTests.cs",
		"test/ssh/Algorithms/Legacy/ScaffoldTests.cs",
		"test/ssh/Profiles/Cnsa/ScaffoldTests.cs",
		"test/ssh/Testing/ScaffoldTests.cs",
		"test/ssh/Audit/ScaffoldTests.cs",
		"test/ssh/Audit/Syslog/ScaffoldTests.cs",
		"test/ssh/Server/Policy/ScaffoldTests.cs",
		"test/ssh/Server/Admin/ScaffoldTests.cs",
		"test/ssh/Server/Terminal/ScaffoldTests.cs",
		"test/ssh/Broker/ScaffoldTests.cs",
		"test/ssh/Resume/ScaffoldTests.cs",
		"test/ssh/Automation/ScaffoldTests.cs",
		"test/ssh/Certificates/ScaffoldTests.cs",
		"test/ssh/Signatures/ScaffoldTests.cs",
		"test/ssh/HostKeys/Rotation/ScaffoldTests.cs",
		"test/ssh/Authentication/Kem/ScaffoldTests.cs",
		"test/ssh/Algorithms/Experimental/ScaffoldTests.cs",
		"test/ssh/Extensions/Experimental/ScaffoldTests.cs",
		"test/ssh/Tunnels/Tcp/ScaffoldTests.cs",
		"test/ssh/Tunnels/Socks5/ScaffoldTests.cs",
		"test/ssh/Tunnels/HttpConnect/ScaffoldTests.cs",
		"test/ssh/Tunnels/X11/ScaffoldTests.cs",
		"test/ssh/Carriers/Proxy/ScaffoldTests.cs",
		"test/ssh/Carriers/Tls/ScaffoldTests.cs",
		"test/ssh/Carriers/WebSocket/ScaffoldTests.cs",
		"test/ssh/Carriers/ProxyProtocol/ScaffoldTests.cs",
		"test/ssh/Carriers/CallHome/ScaffoldTests.cs",
		"test/ssh/Sftp/Protocol/ScaffoldTests.cs",
		"test/ssh/Sftp/Client/ScaffoldTests.cs",
		"test/ssh/Sftp/Server/ScaffoldTests.cs",
		"test/ssh/Client/ScaffoldTests.cs",
		"test/ssh/Server/ScaffoldTests.cs",
	];

	/// <summary>
	/// Finds the faults of the documents, of the tests, and of the link between them.
	/// </summary>
	/// <param name="documents">The path and the text of each file of the test-case folder.</param>
	/// <param name="tests">The C# files of the SSH tests.</param>
	/// <param name="scaffolds">The paths of the test files of which one test needs no case.</param>
	/// <returns>The findings.</returns>
	public static IReadOnlyList<SourceViolation> Find(IReadOnlyList<(string Path, string Text)> documents, IReadOnlyList<CSharpSourceFile> tests, IReadOnlyList<string> scaffolds) =>
		TestCaseRules.Find(CASE_FOLDER, documents, tests, ExemptFolders, scaffolds);

	/// <summary>
	/// Finds the entries of the scaffold list that are not a full repository path of an existing SSH test file without a
	/// case. The disk is read, so a file counts before it is committed.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="scaffolds">The listed paths.</param>
	/// <returns>One finding per wrong entry.</returns>
	public static IReadOnlyList<SourceViolation> FindScaffoldFaults(string repositoryRoot, IReadOnlyList<string> scaffolds)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentNullException.ThrowIfNull(scaffolds);

		List<SourceViolation> violations = [];

		foreach (string entry in scaffolds)
		{
			string path = Path.Combine(repositoryRoot, entry);
			string? fault = !ScaffoldPathPattern().IsMatch(entry) ? $"is not the full repository path of a C# file under {SshRepositoryFiles.TEST_FOLDER}/"
				: !File.Exists(path) ? "does not exist"
				: CaseMentionPattern().IsMatch(File.ReadAllText(path)) ? "names a case, so it is not a scaffold file"
				: null;

			if (fault is not null)
			{
				violations.Add(new SourceViolation(entry, 0, RULE, $"the scaffold entry {fault}"));
			}
		}

		return violations;
	}

	[GeneratedRegex(@"^test/ssh/(?:(?!\.\./)[^/\\]+/)*[^/\\]+\.cs$", RegexOptions.CultureInvariant)]
	private static partial Regex ScaffoldPathPattern();

	[GeneratedRegex(@"\bTC-[A-Z0-9]+-\d", RegexOptions.CultureInvariant)]
	private static partial Regex CaseMentionPattern();
}
