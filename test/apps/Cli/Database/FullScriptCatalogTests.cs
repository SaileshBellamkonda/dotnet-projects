// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of what the catalog accepts as a full-install script, which creates a schema at the version of its number.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FullScriptCatalogTests
{
	[Fact]
	public void Load_FullScript_IsListedUnderItsOwnNameAndIsNoNumberedScript()
	{
		ScriptCatalog catalog = ScriptCatalog.Load(ScriptList.Of("core/1", "core/2", "core/3", "core/full/2"));

		ScriptDeclaration full = catalog.Scripts["core/full/00002"];
		Assert.Equal("core/full/00002", full.Script.Id);
		Assert.Equal("core", full.Script.Schema);
		Assert.Equal(2, full.Script.Number);
		Assert.Empty(full.Requires);
		Assert.Equal(3, catalog.LastNumber("core"));
	}

	[Theory]
	[InlineData("core/1,core/2,core/full/1", "2 to 2")]
	[InlineData("core/1,core/2,core/full/3", "2 to 2")]
	[InlineData("core/1,core/3,core/full/2", "no script 00002")]
	[InlineData("core/1,core/2,logging/full/2", "'logging'")]
	[InlineData("core/1,core/2,logging/1,core/full/2 ! logging/1", "'breaks'")]
	[InlineData("core/1,core/2,logging/1 < core/full/2,core/full/2", "full-install script")]
	[InlineData("core/1,core/2 ! logging/full/2,logging/1,logging/2,logging/full/2 < core/2", "full-install script")]
	[InlineData("core/1,core/2,core/full/2 < core/1", "its own schema")]
	// A full script stands for the repairs below its number, so it needs what each of them follows.
	[InlineData("core/1,core/2 ! logging/2,logging/1,logging/2 < core/2,logging/full/2", "logging/full/00002 does not require core/00002")]
	public void Load_BadFullScript_Fails(string scripts, string expected)
	{
		ArgumentNullException.ThrowIfNull(scripts);
		ArgumentNullException.ThrowIfNull(expected);

		AssertInvalid(ScriptList.Of(scripts.Split(',')), expected);
	}

	[Theory]
	[InlineData("core/full/00002-a.pgsql", "core/full/00002-b.pgsql", "two full-install scripts with the number 00002")]
	[InlineData("core/Full/00002-a.pgsql", null, "core/Full/00002-a.pgsql")]
	[InlineData("core/full/full-00002.pgsql", null, "core/full/full-00002.pgsql")]
	public void Load_BadFullScriptName_Fails(string first, string? second, string expected)
	{
		string[] paths = ["core/00001-a.pgsql", "core/00002-a.pgsql", first];
		ScriptList source = new(
			"""{ "core/00001": {}, "core/00002": {}, "core/full/00002": {} }""",
			second is null ? paths : [.. paths, second]);

		AssertInvalid(source, expected);
	}

	[Fact]
	public void ListScripts_Folder_HoldsTheFullScripts()
	{
		using BreakFolder folder = new(full: true);

		Assert.Contains("extra/full/00002-step.pgsql", folder.Source.ListScripts());
	}

	private static void AssertInvalid(IScriptSource source, string expected)
	{
		InvalidDataException exception = Assert.Throws<InvalidDataException>(() => ScriptCatalog.Load(source));

		Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
	}
}
