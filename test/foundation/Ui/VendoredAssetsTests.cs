// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace GoldBull.Ui;

/// <summary>
/// Holds the third-party scripts the kit serves to their version file: every package at an exact version, every file as
/// listed, and every module the code editor asks for under the name it asks for.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class VendoredAssetsTests
{
	private const string VERSION_FILE = "VENDORED_VERSIONS";

	// The vendor folder of the kit, copied beside the tests.
	private static readonly string _vendor = Path.Combine(AppContext.BaseDirectory, "ui-vendor");

	[Fact]
	public void TheOnlyChangeToTheCodeOfAModule_IsTheMarkedNonceLineOfTheView()
	{
		string[] patched = [.. Directory.EnumerateFiles(Path.Combine(_vendor, "codemirror"), "*", SearchOption.AllDirectories)
			.Where(static path => !path.Contains($"{Path.DirectorySeparatorChar}licenses{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
				&& File.ReadAllText(path).Contains("GoldBull patch", StringComparison.Ordinal))];

		string view = Assert.Single(patched);
		Assert.EndsWith("view@6", view, StringComparison.Ordinal);
		string code = File.ReadAllText(view);
		// Without a nonce of its own the style element of the editor takes the one of the page; the upstream line has no fallback.
		Assert.Contains("EditorView.cspNonce = /*@__PURE__*/Facet.define({ combine: values => values.length ? values[0] : ((typeof window != \"undefined\" && window.lumeoCdn && window.lumeoCdn.cspNonce) || \"\") });", code, StringComparison.Ordinal);
		Assert.DoesNotContain("values[0] : \"\" });", code, StringComparison.Ordinal);
	}

	[Fact]
	public void TheVersionFile_NamesEveryPackageAtAnExactVersion()
	{
		string[][] packages = Records("package");
		string[] owners = [.. Records("file").Select(static file => file[3]).Distinct(StringComparer.Ordinal)];

		Assert.NotEmpty(packages);
		Assert.All(packages, static package =>
		{
			Assert.Matches(ExactVersion(), package[2]);
			Assert.NotEmpty(package[3]);
			Assert.StartsWith("sha512-", package[4], StringComparison.Ordinal);
		});
		Assert.Equal(
			packages.Select(static package => $"{package[1]}@{package[2]}").Order(StringComparer.Ordinal),
			owners.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void EveryListedFile_ExistsWithItsListedContent()
		=> Assert.All(Records("file"), static file =>
		{
			string path = Path.Combine(_vendor, file[1]);

			Assert.True(File.Exists(path), $"{VERSION_FILE} lists '{file[1]}', which does not exist.");
			Assert.Equal(file[2], Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))));
		});

	[Fact]
	public void EveryFileOfTheFolder_IsListed()
	{
		IEnumerable<string> present = Directory.EnumerateFiles(_vendor, "*", SearchOption.AllDirectories)
			.Select(static path => Path.GetRelativePath(_vendor, path).Replace('\\', '/'))
			.Where(static path => path is not VERSION_FILE);

		Assert.Equal(Records("file").Select(static file => file[1]).Order(StringComparer.Ordinal), present.Order(StringComparer.Ordinal));
	}

	// The editor builds these addresses itself, without an extension.
	[Theory]
	[InlineData("codemirror/@codemirror/state@6")]
	[InlineData("codemirror/@codemirror/view@6")]
	[InlineData("codemirror/@codemirror/language@6")]
	[InlineData("codemirror/@codemirror/commands@6")]
	[InlineData("codemirror/@codemirror/search@6")]
	[InlineData("codemirror/@codemirror/autocomplete@6")]
	[InlineData("codemirror/@codemirror/lang-json@6")]
	[InlineData("codemirror/@codemirror/theme-one-dark@6")]
	[InlineData("codemirror/@lezer/highlight@1")]
	[InlineData("echarts/echarts.min.js")]
	public void TheScriptsThatAreAskedFor_AreListed(string path)
		=> Assert.Contains(Records("file"), file => string.Equals(file[1], path, StringComparison.Ordinal));

	// A bare name or an address of another host would not resolve, and a second address of a module loads a second copy.
	[Fact]
	public void EveryImportOfAModule_PointsAtAListedFile()
	{
		HashSet<string> listed = new(Records("file").Select(static file => file[1]), StringComparer.Ordinal);
		string[] modules = [.. listed.Where(static path => path.StartsWith("codemirror/", StringComparison.Ordinal) && !path.EndsWith(".txt", StringComparison.Ordinal))];
		List<string> unresolved = [];
		int imports = 0;

		foreach (string module in modules)
		{
			Uri address = new(new Uri("https://vendor.invalid/"), module);

			foreach (Match match in ModuleName().Matches(File.ReadAllText(Path.Combine(_vendor, module))))
			{
				string name = match.Groups["name"].Value;
				imports++;

				if (!name.StartsWith('.') || !listed.Contains(new Uri(address, name).AbsolutePath.TrimStart('/')))
				{
					unresolved.Add($"{module}: {name}");
				}
			}
		}

		Assert.True(imports > 0, "No import was read.");
		Assert.Empty(unresolved);
	}

	private static string[][] Records(string kind)
		=>
		[
			.. File.ReadLines(Path.Combine(_vendor, VERSION_FILE))
				.Select(static line => line.Split('\t'))
				.Where(fields => string.Equals(fields[0], kind, StringComparison.Ordinal)),
		];

	[GeneratedRegex(@"^\d+\.\d+\.\d+$")]
	private static partial Regex ExactVersion();

	[GeneratedRegex("""^[ \t]*(?:(?:import|export)\b[\w$*{},\s]*?\bfrom|import)[ \t]*(?<quote>['"])(?<name>[^'"\r\n]+)\k<quote>""", RegexOptions.Multiline)]
	private static partial Regex ModuleName();
}
