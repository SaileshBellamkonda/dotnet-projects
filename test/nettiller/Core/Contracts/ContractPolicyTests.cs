// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Source scans over the files of the contract layer: no sleeping or wall-clock time, no reflection, and no use of the <c>var</c> keyword.
/// </summary>
/// <remarks>
/// The scans cover the product files named below and the test files of this folder except this one (which holds the patterns). The repository-wide scans belong to
/// the architecture tests; these keep the files of the contract layer clean on their own, so a violation also fails in this project.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ContractPolicyTests
{
	private static readonly string[] _productFolders = ["Engine", "Capabilities"];

	private static readonly string[] _productFiles =
	[
		"Drivers/CandidateLifetime.cs", "Drivers/CommitFeatures.cs", "Drivers/CommitModel.cs", "Drivers/CommitSpec.cs", "Drivers/ConfigSpec.cs", "Drivers/ConfirmUnit.cs",
		"Drivers/DescriptorChecks.cs", "Drivers/DetectionSignature.cs", "Drivers/DriverContext.cs", "Drivers/DriverExtensionValidator.cs", "Drivers/DriverRead.cs", "Drivers/DriverReadResult.cs", "Drivers/DriverSecret.cs",
		"Drivers/EnableSpec.cs", "Drivers/ErrorPattern.cs", "Drivers/ErrorScope.cs", "Drivers/IPlatformExtension.cs", "Drivers/ModeRule.cs", "Drivers/PatternOrigin.cs", "Drivers/PlatformDescriptor.cs",
		"Drivers/PlatformExtensionAttachment.cs", "Drivers/PlatformExtensionOverlay.cs", "Drivers/PlatformMode.cs", "Drivers/PlatformViolation.cs", "Drivers/PromptSpec.cs", "Drivers/ReadPattern.cs", "Drivers/ReadPatternRole.cs", "Drivers/RejectModel.cs",
		"Drivers/SaveSpec.cs", "Drivers/SetupStep.cs", "Drivers/SetupStepRole.cs", "Drivers/TerminalSpec.cs", "Drivers/TimingSpec.cs",
		"Exceptions/DeviceAuthorizationException.cs", "Exceptions/DeviceProtocolException.cs", "Exceptions/DeviceStateImpact.cs", "Exceptions/NetTillerFailureKind.cs", "Exceptions/NetTillerFailureTable.cs", "Exceptions/VerifyOutcome.cs",
		"Files/IFileTransferProvider.cs",
		"Features/DriversBuilderExtensions.cs",
	];

	private static string[] ProductFiles() =>
	[
		.. _productFiles.Select(static file => Path.Combine(ContractSources.ProductDirectory, file)),
		.. _productFolders.SelectMany(static folder => Directory.EnumerateFiles(Path.Combine(ContractSources.ProductDirectory, folder), "*.cs", SearchOption.AllDirectories)),
	];

	private static string[] TestFiles() =>
	[
		.. Directory.EnumerateFiles(Path.Combine(ContractSources.TestsDirectory, "Contracts"), "*.cs")
			.Where(static file => !string.Equals(Path.GetFileName(file), nameof(ContractPolicyTests) + ".cs", StringComparison.Ordinal)),
	];

	[GeneratedRegex(@"Task\.Delay|Thread\.Sleep|DateTime\.(?:UtcNow|Now)\b|DateTimeOffset\.(?:UtcNow|Now)\b|new\s+System\.Threading\.Timer|new\s+Timer\(|Stopwatch\.|Environment\.TickCount", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex BannedTimeApi();

	[GeneratedRegex(@"System\.Reflection|Activator\.|Type\.GetType|MakeGenericType|\.GetMethod\(|\.GetProperty\(|Assembly\.Load", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex ReflectionApi();

	[GeneratedRegex(@"\bvar\s+\w+\s*=", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex VarKeyword();

	private static string[] Offenders(IEnumerable<string> files, Regex pattern) =>
		[.. files.Where(file => pattern.IsMatch(File.ReadAllText(file))).Select(static file => Path.GetFileName(file))];

	/// <summary>
	/// Verifies that every file of the list above exists, so the list cannot silently go stale when a file is renamed.
	/// </summary>
	[Fact]
	public void ProductFiles_AllExist()
	{
		// Act
		string[] missing = [.. _productFiles.Where(static file => !File.Exists(Path.Combine(ContractSources.ProductDirectory, file)))];

		// Assert
		Assert.Empty(missing);
	}

	/// <summary>
	/// Verifies that no scanned file sleeps or reads wall-clock time: every wait is a read, and time comes only from the time provider.
	/// </summary>
	[Fact]
	public void ContractFiles_UseNoSleepAndNoWallClock()
	{
		// Act / Assert
		Assert.Empty(Offenders(ProductFiles(), BannedTimeApi()));
		Assert.Empty(Offenders(TestFiles(), BannedTimeApi()));
	}

	/// <summary>
	/// Verifies that no scanned product file uses reflection, which the native-AOT build cannot rely on.
	/// </summary>
	[Fact]
	public void ContractProductFiles_UseNoReflection()
	{
		// Act / Assert
		Assert.Empty(Offenders(ProductFiles(), ReflectionApi()));
	}

	/// <summary>
	/// Verifies that no scanned file uses the <c>var</c> keyword, which the repository forbids in favour of explicit types.
	/// </summary>
	[Fact]
	public void ContractFiles_SpellOutTheirTypes()
	{
		// Act / Assert
		Assert.Empty(Offenders(ProductFiles(), VarKeyword()));
		Assert.Empty(Offenders(TestFiles(), VarKeyword()));
	}

	/// <summary>
	/// Verifies that the folder of the read engine declares no public type, so its namespace needs no global using.
	/// </summary>
	[Fact]
	public void EngineFolder_DeclaresNoPublicType()
	{
		// Arrange
		string[] declarations = [.. Directory.EnumerateFiles(Path.Combine(ContractSources.ProductDirectory, "Engine"), "*.cs").Where(static file => PublicType().IsMatch(File.ReadAllText(file)))];

		// Assert
		Assert.Empty(declarations);
		Assert.DoesNotContain("GoldBull.NetTiller.Core.Engine", ContractSources.ReadProduct("build/Project.props"), StringComparison.Ordinal);
	}

	[GeneratedRegex(@"^public\s+(?:sealed\s+|static\s+|abstract\s+|readonly\s+|partial\s+)*(?:class|record|struct|enum|interface)\b", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex PublicType();
}
