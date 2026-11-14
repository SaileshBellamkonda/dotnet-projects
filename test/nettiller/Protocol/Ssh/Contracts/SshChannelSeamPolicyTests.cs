// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Source scans over the SSH channel seam: the six channel types of the package and the two test files that belong to them hold no sleeping or wall-clock time and no use of the <c>var</c> keyword.
/// </summary>
/// <remarks>
/// The repository-wide scans belong to the architecture tests (which also scan this package for reflection); these keep the files of the channel seam clean on their own, so a violation
/// also fails in this project.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SshChannelSeamPolicyTests
{
	private static readonly string[] _productFiles = ["ISshChannel.cs", "ISshChannelProvider.cs", "SshChannelCapabilities.cs", "SshChannelExit.cs", "SshChannelKind.cs", "SshChannelOptions.cs"];

	private static readonly string[] _testFiles = ["Contracts/SshChannelProviderTests.cs", "Contracts/FakeSshChannels.cs"];

	// The directory of these test sources comes from the directory the build bakes into the test assembly (the NetTillerSshTestsDirectory assembly metadata of the project file), so the scans
	// do not depend on the working directory of the runner.
	private static string TestsDirectory => SourceTree.FromAssemblyMetadata(typeof(SshChannelSeamPolicyTests).Assembly, "NetTillerSshTestsDirectory");

	private static string ProductDirectory => Path.GetFullPath(Path.Combine(TestsDirectory, "..", "..", "..", "..", "src", "nettiller", "Protocol", "Ssh"));

	private static string[] ScannedFiles() =>
	[
		.. _productFiles.Select(static file => Path.Combine(ProductDirectory, file)),
		.. _testFiles.Select(static file => Path.Combine(TestsDirectory, file)),
	];

	[GeneratedRegex(@"Task\.Delay|Thread\.Sleep|DateTime\.(?:UtcNow|Now)\b|DateTimeOffset\.(?:UtcNow|Now)\b|new\s+System\.Threading\.Timer|new\s+Timer\(|Stopwatch\.|Environment\.TickCount", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex BannedTimeApi();

	[GeneratedRegex(@"\bvar\s+\w+\s*=", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex VarKeyword();

	private static (string Name, string Text)[] Read(IEnumerable<string> files) =>
		[.. files.Select(static file => (Name: Path.GetFileName(file), Text: File.ReadAllText(file)))];

	private static string[] Offenders((string Name, string Text)[] sources, Regex pattern) =>
		[.. sources.Where(source => pattern.IsMatch(source.Text)).Select(static source => source.Name)];

	/// <summary>
	/// Verifies that every scanned file exists, so the scans cannot silently go stale when a file is renamed or moved.
	/// </summary>
	[Fact]
	public void ScannedFiles_AllExist()
	{
		// Act
		string[] missing = [.. ScannedFiles().Where(static file => !File.Exists(file)).Select(static file => Path.GetFileName(file))];

		// Assert
		Assert.Empty(missing);
	}

	/// <summary>
	/// Verifies that the scans cover the six channel types and the two test files that moved with them, so a file cannot be dropped from the list without a failure.
	/// </summary>
	[Fact]
	public void ScannedFiles_AreTheSixChannelTypesAndTheTwoMovedTestFiles()
	{
		// Act
		string[] names = [.. ScannedFiles().Select(static file => Path.GetFileName(file))];

		// Assert
		Assert.Equal(
			["ISshChannel.cs", "ISshChannelProvider.cs", "SshChannelCapabilities.cs", "SshChannelExit.cs", "SshChannelKind.cs", "SshChannelOptions.cs", "SshChannelProviderTests.cs", "FakeSshChannels.cs"],
			names);
	}

	/// <summary>
	/// Verifies that no scanned file sleeps or reads wall-clock time: every wait is a read, and time comes only from the time provider.
	/// </summary>
	[Fact]
	public void ContractFiles_UseNoSleepAndNoWallClock()
	{
		// Act / Assert
		Assert.Empty(Offenders(Read(ScannedFiles()), BannedTimeApi()));
	}

	/// <summary>
	/// Verifies that no scanned file uses the <c>var</c> keyword, which the repository forbids in favour of explicit types.
	/// </summary>
	[Fact]
	public void ContractFiles_SpellOutTheirTypes()
	{
		// Act / Assert
		Assert.Empty(Offenders(Read(ScannedFiles()), VarKeyword()));
	}

	/// <summary>
	/// Verifies that the time pattern flags each banned call, so the scan above bites on a file that holds one of them.
	/// </summary>
	/// <param name="text">A line of code that sleeps or reads wall-clock time.</param>
	[Theory]
	[InlineData("await Task.Delay(10, token);")]
	[InlineData("Thread.Sleep(10);")]
	[InlineData("DateTime stamp = DateTime.UtcNow;")]
	[InlineData("DateTime stamp = DateTime.Now;")]
	[InlineData("DateTimeOffset stamp = DateTimeOffset.UtcNow;")]
	[InlineData("DateTimeOffset stamp = DateTimeOffset.Now;")]
	[InlineData("using System.Threading.Timer timer = new System.Threading.Timer(callback);")]
	[InlineData("Timer timer = new Timer(callback);")]
	[InlineData("long ticks = Stopwatch.GetTimestamp();")]
	[InlineData("int ticks = Environment.TickCount;")]
	public void BannedTimeApi_WithABannedCall_FlagsTheFile(string text)
	{
		// Act
		string[] offenders = Offenders([("Seeded.cs", text)], BannedTimeApi());

		// Assert
		Assert.Equal(["Seeded.cs"], offenders);
	}

	/// <summary>
	/// Verifies that the time pattern leaves code alone that takes its time from the time provider.
	/// </summary>
	[Fact]
	public void BannedTimeApi_WithTheTimeProvider_FlagsNothing()
	{
		// Act
		string[] offenders = Offenders([("Clean.cs", "DateTimeOffset stamp = timeProvider.GetUtcNow(); await Task.Yield();")], BannedTimeApi());

		// Assert
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies that the keyword pattern flags a declaration that uses <c>var</c>, so the scan above bites on a file that holds one.
	/// </summary>
	/// <param name="text">A line of code that declares a local with the <c>var</c> keyword.</param>
	[Theory]
	[InlineData("var count = 1;")]
	[InlineData("var\tcount=1;")]
	[InlineData("foreach (string name in names) { var length = name.Length; }")]
	public void VarKeyword_WithAVarDeclaration_FlagsTheFile(string text)
	{
		// Act
		string[] offenders = Offenders([("Seeded.cs", text)], VarKeyword());

		// Assert
		Assert.Equal(["Seeded.cs"], offenders);
	}

	/// <summary>
	/// Verifies that the keyword pattern leaves a declaration alone that spells out its type, even when a name only starts with the letters of the keyword.
	/// </summary>
	[Fact]
	public void VarKeyword_WithASpelledOutType_FlagsNothing()
	{
		// Act
		string[] offenders = Offenders([("Clean.cs", "int count = 1; string variable = \"\"; int varnish = 2;")], VarKeyword());

		// Assert
		Assert.Empty(offenders);
	}
}
