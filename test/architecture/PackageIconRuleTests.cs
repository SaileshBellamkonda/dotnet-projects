// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Guards that every packable project packs the logo of the repository as its package icon. The icon is added for all of
/// them by <c>build/BeforeMicrosoftNETSdkTargets.props</c>; <c>scripts/pwsh/Test-PackageContent.ps1</c> checks the packed files.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class PackageIconRuleTests
{
	/// <summary>The file name of the icon, in the build folder and in every package.</summary>
	private const string ICON_FILE = "package-icon.png";

	/// <summary>The repository-relative path of the icon.</summary>
	private const string ICON_PATH = "build/" + ICON_FILE;

	/// <summary>The repository-relative path of the file that adds the icon to every packable project.</summary>
	private const string BUILD_FILE = "build/BeforeMicrosoftNETSdkTargets.props";

	/// <summary>The size from which NuGet.org rejects an icon, in bytes (1 MB).</summary>
	private const int MAXIMUM_BYTES = 1_048_576;

	/// <summary>The width and the height of the icon in pixels.</summary>
	private const int SIDE = 128;

	private static readonly byte[] _pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	/// <summary>
	/// Verifies that the icon is a square PNG of 128 pixels, which NuGet accepts.
	/// </summary>
	[Fact]
	public void Icon_ShouldBeASquarePngOfTheAgreedSize()
	{
		// Arrange
		byte[] bytes = File.ReadAllBytes(Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, ICON_PATH));

		// Act
		List<string> violations = FindIconViolations(bytes);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{ICON_PATH} is not a usable package icon", violations));
	}

	/// <summary>
	/// Verifies that the icon rule reports bytes that are not a PNG, a PNG of another size and a file that is too large.
	/// </summary>
	[Fact]
	public void IconRule_ReportsAWrongFile()
	{
		// Act
		List<string> notPng = FindIconViolations([1, 2, 3]);
		List<string> wrongSize = FindIconViolations(Png(64, 128));
		List<string> tooLarge = FindIconViolations([.. Png(SIDE, SIDE), .. new byte[MAXIMUM_BYTES]]);

		// Assert
		Assert.Contains("PNG", Assert.Single(notPng), StringComparison.Ordinal);
		Assert.Contains("64 x 128", Assert.Single(wrongSize), StringComparison.Ordinal);
		Assert.Contains("larger", Assert.Single(tooLarge), StringComparison.Ordinal);
		Assert.Empty(FindIconViolations(Png(SIDE, SIDE)));
	}

	/// <summary>
	/// Verifies that the build file sets the icon for every packable project that names none and packs the file for them.
	/// </summary>
	[Fact]
	public void BuildFile_ShouldPackTheIconForEveryPackableProject()
	{
		// Arrange
		string text = RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, BUILD_FILE)!;

		// Act
		List<string> violations = FindBuildFileViolations(text);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{BUILD_FILE} does not pack the package icon", violations));
	}

	/// <summary>
	/// Verifies that the build file rule reports a file that lacks the property, the item or the packable condition.
	/// </summary>
	[Fact]
	public void BuildFileRule_ReportsAMissingPropertyItemOrCondition()
	{
		// Arrange
		const string complete = """
			<PropertyGroup Condition=" '$(IsPackable)' == 'true' And '$(PackageIcon)' == '' ">
				<PackageIcon>package-icon.png</PackageIcon>
				<PackRepositoryIcon>true</PackRepositoryIcon>
			</PropertyGroup>
			<ItemGroup Condition=" '$(PackRepositoryIcon)' == 'true' ">
				<None Include="$(MSBuildThisFileDirectory)package-icon.png" Pack="true" PackagePath="" Visible="false" />
			</ItemGroup>
			""";

		// Act
		List<string> withoutProperty = FindBuildFileViolations(complete.Replace("<PackageIcon>package-icon.png</PackageIcon>", string.Empty, StringComparison.Ordinal));
		List<string> withoutItem = FindBuildFileViolations(complete.Replace("Pack=\"true\"", string.Empty, StringComparison.Ordinal));
		List<string> withoutCondition = FindBuildFileViolations(complete.Replace("'$(IsPackable)' == 'true' And ", string.Empty, StringComparison.Ordinal));

		// Assert
		Assert.Empty(FindBuildFileViolations(complete));
		Assert.Contains("PackageIcon", Assert.Single(withoutProperty), StringComparison.Ordinal);
		Assert.Contains("None", Assert.Single(withoutItem), StringComparison.Ordinal);
		Assert.Contains("IsPackable", Assert.Single(withoutCondition), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a project that names a <c>PackageIcon</c> of its own packs it itself, so that the package is not left with a
	/// <c>.nuspec</c> that declares an icon it does not hold.
	/// </summary>
	[Fact]
	public void ProjectsWithTheirOwnIcon_ShouldPackIt()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations =
		[
			.. graph.Projects
				.Select(static project => (Project: project.RelativePath, Document: XDocument.Load(Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, project.RelativePath))))
				.Where(static pair => !PacksItsOwnIcon(pair.Document))
				.Select(static pair => pair.Project),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Projects that name a PackageIcon and do not pack it", violations));
	}

	/// <summary>
	/// Verifies that the own-icon rule reports a project that names an icon without packing a file of that name.
	/// </summary>
	[Fact]
	public void OwnIconRule_ReportsAnIconThatIsNotPacked()
	{
		// Arrange
		XDocument none = XDocument.Parse("<Project><PropertyGroup><Description>x</Description></PropertyGroup></Project>");
		XDocument named = XDocument.Parse("<Project><PropertyGroup><PackageIcon>logo.png</PackageIcon></PropertyGroup></Project>");
		XDocument packed = XDocument.Parse("<Project><PropertyGroup><PackageIcon>logo.png</PackageIcon></PropertyGroup><ItemGroup><None Include=\"assets\\logo.png\" Pack=\"true\" PackagePath=\"\" /></ItemGroup></Project>");

		// Assert
		Assert.True(PacksItsOwnIcon(none));
		Assert.False(PacksItsOwnIcon(named));
		Assert.True(PacksItsOwnIcon(packed));
	}

	/// <summary>
	/// Judges the bytes of the icon.
	/// </summary>
	/// <param name="bytes">The content of the file.</param>
	/// <returns>One message per problem.</returns>
	private static List<string> FindIconViolations(byte[] bytes)
	{
		if (bytes.Length < 24 || !bytes.AsSpan(0, _pngSignature.Length).SequenceEqual(_pngSignature))
		{
			return ["the file is not a PNG"];
		}

		List<string> violations = [];
		int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
		int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
		if (width != SIDE || height != SIDE)
		{
			violations.Add($"the image is {width} x {height} pixels and not {SIDE} x {SIDE}");
		}

		if (bytes.Length >= MAXIMUM_BYTES)
		{
			violations.Add($"the file is larger than {MAXIMUM_BYTES} bytes, which NuGet.org rejects");
		}

		return violations;
	}

	/// <summary>
	/// Judges the text of the build file.
	/// </summary>
	/// <param name="text">The text of <c>build/BeforeMicrosoftNETSdkTargets.props</c>.</param>
	/// <returns>One message per problem.</returns>
	private static List<string> FindBuildFileViolations(string text)
	{
		List<string> violations = [];
		if (!text.Contains($"<PackageIcon>{ICON_FILE}</PackageIcon>", StringComparison.Ordinal))
		{
			violations.Add($"no PackageIcon property of {ICON_FILE}");
		}

		if (!text.Contains("<None Include=\"$(MSBuildThisFileDirectory)" + ICON_FILE + "\" Pack=\"true\"", StringComparison.Ordinal))
		{
			violations.Add($"no None item of {ICON_FILE} with Pack=\"true\"");
		}

		if (!text.Contains("Condition=\" '$(IsPackable)' == 'true' And '$(PackageIcon)' == '' \"", StringComparison.Ordinal))
		{
			violations.Add("the PackageIcon property is not conditioned on IsPackable and an empty PackageIcon");
		}

		return violations;
	}

	/// <summary>
	/// Reports whether a project that names a <c>PackageIcon</c> packs a file of that name.
	/// </summary>
	/// <param name="projectDocument">The loaded project file.</param>
	/// <returns><see langword="true"/> when the project names no icon, or packs a file of the name it names.</returns>
	private static bool PacksItsOwnIcon(XDocument projectDocument)
	{
		string? icon = projectDocument.Descendants("PackageIcon").LastOrDefault()?.Value.Trim();
		if (string.IsNullOrEmpty(icon))
		{
			return true;
		}

		return projectDocument
			.Descendants("None")
			.Where(static item => string.Equals((string?)item.Attribute("Pack"), "true", StringComparison.OrdinalIgnoreCase))
			.Select(static item => ((string?)item.Attribute("Include") ?? string.Empty).Replace('\\', '/'))
			.Any(include => string.Equals(include[(include.LastIndexOf('/') + 1)..], icon, StringComparison.Ordinal));
	}

	/// <summary>
	/// Builds the first bytes of a PNG: the signature, a length and the header chunk type, and the width and height.
	/// </summary>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <returns>The bytes.</returns>
	private static byte[] Png(int width, int height)
	{
		byte[] bytes = new byte[24];
		_pngSignature.CopyTo(bytes, 0);
		System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
		System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);

		return bytes;
	}
}
