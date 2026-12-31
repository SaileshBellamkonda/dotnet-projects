// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace GoldBull.Architecture;

/// <summary>
/// The theming rule of the UI projects that any shell must be able to style: they name no colour and no font of their
/// own, and build no theme.
/// </summary>
/// <remarks>
/// <para>
/// A finding is a hexadecimal colour, a colour function such as <c>rgb()</c>, a named colour in a style declaration or
/// a presentation attribute, a <c>Colors</c> table or a colour built in code, the theme API of Lumeo (its theme service,
/// its theme builder and the calls of its <c>themeManager</c> script), which only a shell uses, a font family other than
/// a generic one, <c>@font-face</c>, a font file and a <c>--ui-*</c> custom property that is not part of the theming
/// contract. Allowed: <c>inherit</c>, <c>currentColor</c>, <c>transparent</c>, the generic font families, the variables
/// of Lumeo, such as <c>--color-*</c> (also as the source of a relative colour, <c>rgb(from var(--color-primary) ...)</c>),
/// the contract's own properties, and <c>typeof(IThemeService)</c>, which asks whether the service is there without using
/// it.
/// </para>
/// <para>
/// Comments are not judged, and neither are fragment references (<c>href="#top"</c>, <c>url(#arrow)</c>), character
/// references (<c>&amp;#8594;</c>) and preprocessor directives. The rule reads text, so a colour that is put together
/// at run time escapes it.
/// </para>
/// </remarks>
internal static partial class UiThemingRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "ui-theming";

	private static readonly ImmutableArray<string> _textExtensions = [".cs", ".razor", ".css", ".js"];

	private static readonly ImmutableArray<string> _fontExtensions = [".eot", ".otf", ".ttf", ".woff", ".woff2"];

	private static readonly FrozenSet<string> _genericFamilies = FrozenSet.Create(
		StringComparer.OrdinalIgnoreCase,
		"serif", "sans-serif", "monospace", "cursive", "fantasy", "system-ui", "ui-serif", "ui-sans-serif", "ui-monospace",
		"ui-rounded", "math", "emoji", "fangsong", "inherit", "initial", "unset", "revert");

	private static readonly FrozenSet<string> _namedColours = FrozenSet.Create(
		StringComparer.OrdinalIgnoreCase,
		"aliceblue", "antiquewhite", "aqua", "aquamarine", "azure", "beige", "bisque", "black", "blanchedalmond", "blue",
		"blueviolet", "brown", "burlywood", "cadetblue", "chartreuse", "chocolate", "coral", "cornflowerblue", "cornsilk",
		"crimson", "cyan", "darkblue", "darkcyan", "darkgoldenrod", "darkgray", "darkgreen", "darkgrey", "darkkhaki",
		"darkmagenta", "darkolivegreen", "darkorange", "darkorchid", "darkred", "darksalmon", "darkseagreen",
		"darkslateblue", "darkslategray", "darkslategrey", "darkturquoise", "darkviolet", "deeppink", "deepskyblue",
		"dimgray", "dimgrey", "dodgerblue", "firebrick", "floralwhite", "forestgreen", "fuchsia", "gainsboro",
		"ghostwhite", "gold", "goldenrod", "gray", "green", "greenyellow", "grey", "honeydew", "hotpink", "indianred",
		"indigo", "ivory", "khaki", "lavender", "lavenderblush", "lawngreen", "lemonchiffon", "lightblue", "lightcoral",
		"lightcyan", "lightgoldenrodyellow", "lightgray", "lightgreen", "lightgrey", "lightpink", "lightsalmon",
		"lightseagreen", "lightskyblue", "lightslategray", "lightslategrey", "lightsteelblue", "lightyellow", "lime",
		"limegreen", "linen", "magenta", "maroon", "mediumaquamarine", "mediumblue", "mediumorchid", "mediumpurple",
		"mediumseagreen", "mediumslateblue", "mediumspringgreen", "mediumturquoise", "mediumvioletred", "midnightblue",
		"mintcream", "mistyrose", "moccasin", "navajowhite", "navy", "oldlace", "olive", "olivedrab", "orange",
		"orangered", "orchid", "palegoldenrod", "palegreen", "paleturquoise", "palevioletred", "papayawhip", "peachpuff",
		"peru", "pink", "plum", "powderblue", "purple", "rebeccapurple", "red", "rosybrown", "royalblue", "saddlebrown",
		"salmon", "sandybrown", "seagreen", "seashell", "sienna", "silver", "skyblue", "slateblue", "slategray",
		"slategrey", "snow", "springgreen", "steelblue", "tan", "teal", "thistle", "tomato", "turquoise", "violet",
		"wheat", "white", "whitesmoke", "yellow", "yellowgreen");

	/// <summary>
	/// Gets the project folders the rule judges, each without the folders of the projects nested in it.
	/// </summary>
	public static ImmutableArray<string> ScannedProjectFolders { get; } = ["src/foundation/Ui", "src/workflow/Ui", "src/workflow/Ui/Approvals", "src/workflow/Ui/Dashboards", "src/dashboards/Ui"];

	/// <summary>
	/// Gets the files that are not judged because they hold a theme. There are none: themes belong to shells. A file
	/// listed here must exist and need its exemption, so that the list can only shrink.
	/// </summary>
	public static ImmutableArray<string> ThemeFiles { get; } = [];

	/// <summary>
	/// Gets the folder of the kit that holds third-party scripts, kept as published. Their colours and fonts are theirs,
	/// so they are not read; a font file there is still a finding.
	/// </summary>
	public static string VendoredFolder => "src/foundation/Ui/wwwroot/vendor/";

	/// <summary>
	/// Gets the custom properties of the theming contract besides those of the chart lanes.
	/// </summary>
	public static ImmutableArray<string> ContractProperties { get; } =
	[
		"--ui-chart-axis",
		"--ui-chart-gridline",
		"--ui-color-serious",
		"--ui-font-mono",
		"--ui-radius-surface",
	];

	/// <summary>
	/// Gets the number of chart lanes of the theming contract.
	/// </summary>
	public static int ChartLanes => 8;

	/// <summary>
	/// Lists the tracked files of a project, leaving out those of the projects nested in its folder.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="projectFolder">The folder of the project, relative to the repository root.</param>
	/// <returns>The repository-relative paths.</returns>
	public static IReadOnlyList<string> Enumerate(ProjectReferenceGraph graph, string projectFolder)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentException.ThrowIfNullOrWhiteSpace(projectFolder);

		ImmutableArray<string> nested =
		[
			.. graph.Projects
				.Select(static project => project.RelativePath[..(project.RelativePath.LastIndexOf('/') + 1)])
				.Where(folder => folder.Length > projectFolder.Length + 1 && folder.StartsWith(projectFolder + "/", StringComparison.Ordinal)),
		];

		return
		[
			.. RepositoryFiles.Enumerate(graph.RepositoryRoot, projectFolder)
				.Where(path => !nested.Any(folder => path.StartsWith(folder, StringComparison.Ordinal))),
		];
	}

	/// <summary>
	/// Judges one file.
	/// </summary>
	/// <param name="relativePath">The repository-relative path, which tells the kind of the file.</param>
	/// <param name="text">The text of the file; not read for a font file.</param>
	/// <returns>The findings in line order; empty when the file is clean or of a kind the rule does not read.</returns>
	public static IReadOnlyList<SourceViolation> Scan(string relativePath, string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
		ArgumentNullException.ThrowIfNull(text);

		string extension = Path.GetExtension(relativePath);

		if (_fontExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
		{
			return [new SourceViolation(relativePath, 0, $"{RULE} font-file", "a shell ships fonts, a component project does not")];
		}

		if (!_textExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
			|| relativePath.StartsWith(VendoredFolder, StringComparison.Ordinal))
		{
			return [];
		}

		string code = WithoutComments(extension, text);
		code = Blank(code, FragmentReference());

		List<(int Index, string Id, string Found)> findings = [];

		Add(findings, "hex-colour", HexColour().Matches(code));
		Add(findings, "colour-function", ColourFunction().Matches(code));
		Add(findings, "named-colour", StyleDeclaration().Matches(code).Where(static match => HoldsNamedColour(match.Groups["value"].Value)));
		Add(findings, "named-colour", ColourAttribute().Matches(code).Where(static match => _namedColours.Contains(match.Groups["value"].Value)));
		Add(findings, "colour-table", ColourTable().Matches(code));
		Add(findings, "theme", ThemeType().Matches(code));
		Add(findings, "font-family", FontFamilyDeclaration().Matches(code).Where(static match => !IsGenericStack(match.Groups["value"].Value)));
		Add(findings, "font-family", FontFamilyAttribute().Matches(code).Where(static match => !IsGenericStack(match.Groups["value"].Value)));
		Add(findings, "font-family", FontFamilyMember().Matches(code));
		Add(findings, "font-family", FontShorthand().Matches(code).Where(static match => !IsNeutralShorthand(match.Groups["value"].Value)));
		Add(findings, "font-face", FontFace().Matches(code));
		Add(findings, "unknown-property", CustomProperty().Matches(code).Where(static match => !IsContractProperty(match.Value)));

		return
		[
			.. findings
				.OrderBy(static finding => finding.Index)
				.Select(finding => new SourceViolation(
					relativePath,
					LineOf(code, finding.Index),
					$"{RULE} {finding.Id}",
					$"'{finding.Found.Trim()}' does not come from the theme")),
		];
	}

	private static void Add(List<(int Index, string Id, string Found)> findings, string id, IEnumerable<Match> matches)
		=> findings.AddRange(matches.Select(match => (match.Index, id, match.Value)));

	private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

	private static string WithoutComments(string extension, string text)
	{
		if (extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
		{
			char[] characters = text.ToCharArray();

			foreach (SyntaxTrivia trivia in CSharpSyntaxTree.ParseText(text).GetRoot().DescendantTrivia(descendIntoTrivia: false))
			{
				if (trivia.Kind() is SyntaxKind.SingleLineCommentTrivia
					or SyntaxKind.MultiLineCommentTrivia
					or SyntaxKind.SingleLineDocumentationCommentTrivia
					or SyntaxKind.MultiLineDocumentationCommentTrivia)
				{
					Overwrite(characters, trivia.FullSpan.Start, trivia.FullSpan.Length);
				}
			}

			return new string(characters);
		}

		string code = Blank(text, BlockComment());

		if (extension.Equals(".razor", StringComparison.OrdinalIgnoreCase))
		{
			code = Blank(Blank(code, RazorComment()), MarkupComment());
		}

		return extension.Equals(".css", StringComparison.OrdinalIgnoreCase) ? code : Blank(code, LineComment());
	}

	private static string Blank(string text, Regex pattern)
	{
		char[] characters = text.ToCharArray();

		foreach (Match match in pattern.Matches(text))
		{
			Overwrite(characters, match.Index, match.Length);
		}

		return new string(characters);
	}

	// Line breaks stay, so that an offset still tells its line.
	private static void Overwrite(char[] characters, int start, int length)
	{
		for (int index = start; index < start + length && index < characters.Length; index++)
		{
			if (characters[index] is not ('\r' or '\n'))
			{
				characters[index] = ' ';
			}
		}
	}

	private static bool HoldsNamedColour(string value) => Word().Matches(value).Any(static word => _namedColours.Contains(word.Value));

	private static bool IsGenericStack(string value)
	{
		string families = FontVariable().Replace(value, string.Empty).Replace(")", string.Empty, StringComparison.Ordinal).Replace("!important", string.Empty, StringComparison.Ordinal);

		foreach (string item in families.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			// A quote at the start opens the name of a font; a later one closes the attribute that holds the style.
			int end = item.AsSpan().IndexOfAny('"', '\'', '<');

			if (end == 0)
			{
				return false;
			}

			if (end > 0)
			{
				string last = item[..end].Trim();
				return last.Length == 0 || _genericFamilies.Contains(last);
			}

			if (!_genericFamilies.Contains(item))
			{
				return false;
			}
		}

		return true;
	}

	private static bool IsNeutralShorthand(string value)
	{
		string first = value.Split(['"', '\'', '<'], 2)[0].Trim();

		return first is "inherit" or "initial" or "unset" or "revert" || first.Contains("var(--", StringComparison.Ordinal);
	}

	private static bool IsContractProperty(string name)
		=> ContractProperties.Contains(name, StringComparer.Ordinal)
			|| Enumerable.Range(0, ChartLanes).Any(lane => name == string.Create(CultureInfo.InvariantCulture, $"--ui-chart-lane-{lane}"))
			// The start of a lane name that code completes with the number.
			|| name == "--ui-chart-lane-";

	[GeneratedRegex(@"/\*.*?\*/", RegexOptions.CultureInvariant | RegexOptions.Singleline, 2000)]
	private static partial Regex BlockComment();

	[GeneratedRegex(@"@\*.*?\*@", RegexOptions.CultureInvariant | RegexOptions.Singleline, 2000)]
	private static partial Regex RazorComment();

	[GeneratedRegex(@"<!--.*?-->", RegexOptions.CultureInvariant | RegexOptions.Singleline, 2000)]
	private static partial Regex MarkupComment();

	[GeneratedRegex(@"^[ \t]*//[^\r\n]*", RegexOptions.CultureInvariant | RegexOptions.Multiline, 2000)]
	private static partial Regex LineComment();

	[GeneratedRegex(@"\bhref\s*=\s*(?:""#[^""]*""|'#[^']*')|url\(\s*[""']?#[^)]*\)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 2000)]
	private static partial Regex FragmentReference();

	[GeneratedRegex(@"(?<![&\w])#(?:[0-9a-fA-F]{8}|[0-9a-fA-F]{6}|[0-9a-fA-F]{4}|[0-9a-fA-F]{3})(?![\w-])", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex HexColour();

	[GeneratedRegex(@"(?<![\w.-])(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\((?!\s*from\s+var\(--color-)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ColourFunction();

	[GeneratedRegex(@"(?<![\w.-])[a-zA-Z-]*(?:[Cc]olor|background|border|outline|fill|stroke|shadow)[a-zA-Z-]*\s*:\s*(?<value>[^;{}""<\r\n]*)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex StyleDeclaration();

	[GeneratedRegex(@"(?<![\w.#-])[a-zA-Z]+(?![\w.(-])", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Word();

	[GeneratedRegex(@"(?<![\w-])(?:fill|stroke|stop-color|flood-color|lighting-color|bgcolor|color|Color|backgroundColor|borderColor|outlineColor)\s*=\s*[""'](?<value>[a-zA-Z]+)[""']", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ColourAttribute();

	[GeneratedRegex(@"\bColors\s*\.|\bSystem\s*\.\s*Drawing\b|\bColor\s*\.\s*From[A-Za-z]+", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ColourTable();

	[GeneratedRegex(@"(?<!\btypeof\(\s*(?:[\w.]+\.)?)\bIThemeService\b|\b(?:ThemeService|ThemeBuilder)\b|\bthemeManager\s*(?:\?\.|\.|\[)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ThemeType();

	[GeneratedRegex(@"(?<![\w-])font-family\s*:\s*(?<value>[^;{}\r\n]*)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 2000)]
	private static partial Regex FontFamilyDeclaration();

	[GeneratedRegex(@"(?<![\w-])font-family\s*=\s*""(?<value>[^""]*)""", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 2000)]
	private static partial Regex FontFamilyAttribute();

	[GeneratedRegex(@"\bFontFamily\b|\bfontFamily\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex FontFamilyMember();

	[GeneratedRegex(@"(?<![\w.-])font\s*:\s*(?<value>[^;{}\r\n]*)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex FontShorthand();

	[GeneratedRegex(@"var\(\s*--(?:ui-font-mono|font-(?:sans|serif|mono))\s*,?", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex FontVariable();

	[GeneratedRegex(@"@{1,2}font-face|fonts\.(?:googleapis|gstatic)\.com", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 2000)]
	private static partial Regex FontFace();

	[GeneratedRegex(@"(?<![\w-])--ui-[a-z0-9-]+", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex CustomProperty();
}
