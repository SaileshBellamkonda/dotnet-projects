// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The dependency rules of the <c>ssh</c> product.
/// </summary>
/// <remarks>
/// <para>
/// An <c>ssh</c> project references only <c>ssh</c> and <c>foundation</c> projects, and no other product references it;
/// applications are exempt, as in every product, and so is <c>berth</c>, which reaches the containers it starts over SSH.
/// Of NetTiller, only its SSH transport (<see cref="NETTILLER_TRANSPORT"/>) references the product, and only
/// <see cref="SSH_CLIENT"/>; see <see cref="MayReference"/>.
/// A contract project (<c>.Abstractions</c>) declares no package and, of the
/// product, references only contract projects.
/// </para>
/// <para>
/// The libraries are written from specifications, so neither <c>src/ssh/</c> nor <c>test/ssh/</c> takes another SSH
/// library. The algorithms come from .NET, so no project of <c>src/ssh/</c> takes a third-party cryptography package;
/// tests and samples may. A package is taken for either by its id, so a library whose id says nothing about what it is
/// has to be added to the pattern. A consumer plugs <c>BouncyCastle.Cryptography</c> in through the public contracts, so
/// the code of <c>src/ssh/</c> does not use its namespace either.
/// </para>
/// <para>
/// The one exception is the project <see cref="BOUNCYCASTLE_PROJECT_FILE"/>, which does that plugging in: it may take
/// <c>BouncyCastle.Cryptography</c> and use its namespace. A project of <c>src/ssh/</c> that references it takes the
/// package with it and is still a finding.
/// </para>
/// </remarks>
internal static partial class SshProductRules
{
	/// <summary>The one project of another product, besides applications and <c>berth</c>, that may reference this one.</summary>
	public const string NETTILLER_TRANSPORT = "NetTiller.Protocol.Ssh";

	/// <summary>The one project of this product that <see cref="NETTILLER_TRANSPORT"/> may reference.</summary>
	public const string SSH_CLIENT = "Ssh.Client";

	/// <summary>The folder of the one project that may use BouncyCastle, with a trailing slash.</summary>
	public const string BOUNCYCASTLE_FOLDER = "src/ssh/Algorithms/BouncyCastle/";

	/// <summary>The name of that project.</summary>
	public const string BOUNCYCASTLE_PROJECT = "Ssh.Algorithms.BouncyCastle";

	/// <summary>The project file of that project.</summary>
	public const string BOUNCYCASTLE_PROJECT_FILE = BOUNCYCASTLE_FOLDER + BOUNCYCASTLE_PROJECT + ".csproj";

	private const string BOUNCYCASTLE_PACKAGE = "BouncyCastle.Cryptography";

	private const string PRODUCT = "ssh";

	/// <summary>The rule on namespaces of SSH libraries.</summary>
	private static readonly ImmutableArray<BannedPattern> _libraryNamespaces =
	[
		new("namespace", LibraryNamespacePattern(), "the ssh product is written from specifications and uses no SSH library"),
	];

	/// <summary>The rule on the namespace of BouncyCastle.</summary>
	private static readonly ImmutableArray<BannedPattern> _cryptographyNamespaces =
	[
		new("namespace", CryptographyNamespacePattern(), "a consumer plugs it in through the public contracts; the ssh product does not use it"),
	];

	/// <summary>
	/// Says whether a project of another product may reference a project of this one: every <c>berth</c> project may, and
	/// <see cref="NETTILLER_TRANSPORT"/> may reference <see cref="SSH_CLIENT"/> and no other.
	/// </summary>
	/// <param name="project">The referencing project.</param>
	/// <param name="target">The name of the referenced <c>ssh</c> project.</param>
	/// <returns><see langword="true"/> when the reference is allowed.</returns>
	public static bool MayReference(ProjectNode project, string target)
	{
		ArgumentNullException.ThrowIfNull(project);
		ArgumentException.ThrowIfNullOrWhiteSpace(target);

		return project.Product == "berth"
			|| (project.Name == NETTILLER_TRANSPORT && target == SSH_CLIENT);
	}

	/// <summary>
	/// Finds the references that cross the boundary of the product, and those from a contract project to a code project of
	/// the product.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One line per offending reference.</returns>
	public static List<string> FindReferenceViolations(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		List<string> violations = [];

		foreach (ProjectNode project in graph.Projects.Where(static project => project.Tier != ProjectTier.App))
		{
			foreach (ProjectEdge edge in project.References)
			{
				string? target = graph.Find(edge.Name)?.Product;

				if (project.Product == PRODUCT)
				{
					if (target is not (PRODUCT or "foundation"))
					{
						violations.Add($"{project.Name} ({PRODUCT}) references {edge.Name}, which is not an ssh or foundation project");
					}
					else if (target == PRODUCT && IsContract(project.Name) && !IsContract(edge.Name))
					{
						violations.Add($"{project.Name} ({PRODUCT}) references {edge.Name}, but a contract project references only ssh contracts and foundation");
					}
				}
				else if (target == PRODUCT && !MayReference(project, edge.Name))
				{
					violations.Add($"{project.Name} ({project.Product}) references {edge.Name} of the ssh product");
				}
			}
		}

		violations.Sort(StringComparer.Ordinal);

		return violations;
	}

	/// <summary>
	/// Finds the packages of the contract projects: those of the project file, of its <c>build/</c> folder and of the
	/// <c>Directory.Build</c> files between the project and <c>src/ssh/</c>. The packages the repository root gives to every
	/// project (analyzers and source link) are not the project's own.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <returns>One <c>project -> package</c> line each.</returns>
	public static List<string> FindAbstractionsPackages(string repositoryRoot)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

		List<string> violations = [];

		foreach (string projectFile in SshRepositoryFiles.ProjectFiles(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER)
			.Where(static file => IsContract(Path.GetFileNameWithoutExtension(file))))
		{
			string relative = SshRepositoryFiles.Relative(repositoryRoot, projectFile);

			violations.AddRange(NetTillerStandaloneRules.LoadManifest(projectFile).PackageReferences
				.Concat(SharedPackages(repositoryRoot, projectFile))
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.Order(StringComparer.Ordinal)
				.Select(package => $"{relative} -> {package}"));
		}

		return violations;
	}

	/// <summary>
	/// Finds the SSH library packages that reach a source or test project of the product: declared by it or by a project
	/// it references, or given to one of them by a shared build file.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <returns>One line per project and package.</returns>
	public static List<string> FindSshLibraryPackages(string repositoryRoot) =>
		FindPackages(
			repositoryRoot,
			[SshRepositoryFiles.SOURCE_FOLDER, SshRepositoryFiles.TEST_FOLDER],
			static (_, _, package) => LibraryPackagePattern().IsMatch(package));

	/// <summary>
	/// Finds the third-party cryptography packages that reach a project below <c>src/ssh/</c> in the same ways. The
	/// packages of .NET (<c>System.</c> and <c>Microsoft.</c>) are not third-party, and
	/// <see cref="BOUNCYCASTLE_PROJECT_FILE"/> may take <c>BouncyCastle.Cryptography</c>.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <returns>One line per project and package.</returns>
	public static List<string> FindCryptographyPackages(string repositoryRoot) =>
		FindPackages(
			repositoryRoot,
			[SshRepositoryFiles.SOURCE_FOLDER],
			static (project, member, package) => !DotNetPackagePattern().IsMatch(package)
				&& CryptographyPackagePattern().IsMatch(package)
				&& !IsBouncyCastleOfItsProject(project, member, package));

	/// <summary>
	/// Finds the uses of the namespace of BouncyCastle in code. Comments and string literals are not code, and a file
	/// below <see cref="BOUNCYCASTLE_FOLDER"/> may use it.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <returns>One finding per use.</returns>
	public static IReadOnlyList<SourceViolation> FindCryptographyNamespaces(CSharpSourceFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		return file.RelativePath.StartsWith(BOUNCYCASTLE_FOLDER, StringComparison.Ordinal)
			? []
			: SourcePatternRules.Scan(file, _cryptographyNamespaces, "cryptography library");
	}

	/// <summary>
	/// Finds the uses of the namespace of an SSH library in code. Comments and string literals are not code.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <returns>One finding per use.</returns>
	public static IReadOnlyList<SourceViolation> FindSshLibraryNamespaces(CSharpSourceFile file) =>
		SourcePatternRules.Scan(file, _libraryNamespaces, "ssh library");

	private static bool IsContract(string projectName) => projectName.EndsWith(".Abstractions", StringComparison.Ordinal);

	/// <summary>
	/// Says whether a package is BouncyCastle, taken by its project file itself and by no referenced project.
	/// </summary>
	private static bool IsBouncyCastleOfItsProject(string projectFile, string memberFile, string package) =>
		projectFile == BOUNCYCASTLE_PROJECT_FILE
		&& memberFile == projectFile
		&& string.Equals(package, BOUNCYCASTLE_PACKAGE, StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Finds the packages of a kind that reach the projects below some folders. The predicate gets the project file, the
	/// project file that brings the package (both relative to the repository root) and the package.
	/// </summary>
	private static List<string> FindPackages(string repositoryRoot, IReadOnlyList<string> folders, Func<string, string, string, bool> isBanned)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

		List<string> violations = [];

		foreach (string projectFile in folders.SelectMany(folder => SshRepositoryFiles.ProjectFiles(repositoryRoot, folder)))
		{
			string relative = SshRepositoryFiles.Relative(repositoryRoot, projectFile);

			foreach (string member in ClosureOf(repositoryRoot, projectFile))
			{
				string name = Path.GetFileNameWithoutExtension(member);
				string memberRelative = SshRepositoryFiles.Relative(repositoryRoot, member);

				violations.AddRange(NetTillerStandaloneRules.LoadManifest(member).PackageReferences
					.Concat(NetTillerStandaloneRules.LoadCentralReferences(repositoryRoot, [member]).PackagesFor(name))
					.Where(package => isBanned(relative, memberRelative, package))
					.Select(package => $"{relative} takes {package} through {name}"));
			}
		}

		return [.. violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
	}

	/// <summary>
	/// Reads the packages of the <c>Directory.Build</c> files from the folder of a project up to <c>src/ssh/</c>.
	/// </summary>
	private static IEnumerable<string> SharedPackages(string repositoryRoot, string projectFile)
	{
		string top = Path.GetFullPath(Path.Combine(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER));

		for (DirectoryInfo? directory = new FileInfo(projectFile).Directory;
			directory is not null && directory.FullName.StartsWith(top, StringComparison.Ordinal);
			directory = directory.Parent)
		{
			foreach (string file in (string[])["Directory.Build.props", "Directory.Build.targets"])
			{
				string path = Path.Combine(directory.FullName, file);

				if (File.Exists(path))
				{
					foreach (string package in NetTillerStandaloneRules.ParseManifest(XDocument.Load(path)).PackageReferences)
					{
						yield return package;
					}
				}
			}
		}
	}

	/// <summary>
	/// Gets the project files a project reaches by project references, itself included.
	/// </summary>
	private static HashSet<string> ClosureOf(string repositoryRoot, string projectFile)
	{
		HashSet<string> reached = new(StringComparer.Ordinal);
		Stack<string> pending = new();
		pending.Push(Path.GetFullPath(projectFile));

		while (pending.Count > 0)
		{
			string current = pending.Pop();

			if (!File.Exists(current) || !reached.Add(current))
			{
				continue;
			}

			foreach (string include in XDocument.Load(current)
				.Descendants("ProjectReference")
				.Select(static element => element.Attribute("Include")?.Value)
				.OfType<string>())
			{
				string target = include
					.Replace("$(SolutionDir)", repositoryRoot + "/", StringComparison.Ordinal)
					.Replace('\\', '/');
				pending.Push(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(current)!, target)));
			}
		}

		return reached;
	}

	[GeneratedRegex("ssh|sftp|renci|rebex|chilkat|winscp", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex LibraryPackagePattern();

	[GeneratedRegex(@"^(?:System|Microsoft)\.", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex DotNetPackagePattern();

	// The short names count only as a whole part of an id.
	[GeneratedRegex(
		@"crypt|bouncycastle|libsodium|openssl|boringssl|wolfssl|mbedtls|liboqs|argon2|chacha|blake[23]|25519|secp256k1|(?:^|\.)(?:nacl|nsec|sodium)(?:\.|$)",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex CryptographyPackagePattern();

	[GeneratedRegex(@"\bOrg\s*\.\s*BouncyCastle\b(?:\s*\.\s*\w+)*", RegexOptions.CultureInvariant)]
	private static partial Regex CryptographyNamespacePattern();

	// The trailing part takes the whole dotted name, so one use is one finding.
	[GeneratedRegex(@"\b(?:Renci|SshNet|FxSsh|Rebex|Chilkat|WinSCP|Tmds\s*\.\s*Ssh|DevTunnels\s*\.\s*Ssh)\b(?:\s*\.\s*\w+)*", RegexOptions.CultureInvariant)]
	private static partial Regex LibraryNamespacePattern();
}
