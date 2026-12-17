// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

public sealed partial class RunCommandTests
{
	/// <summary>The catalog of a directory selects the templates by platform and command, and their rows are joined.</summary>
	[Fact]
	public void Run_Catalog_SelectsTheTemplatesOfTheCommand()
	{
		// Arrange
		using BundleWorkspace workspace = Catalog();
		workspace.AddSource("input.txt", "1 eth0\n1 mtu 1500\n2 eth1\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show interfaces", Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		result.AssertExitCode(0);
		AssertEqualJson("""[{"ID": "1", "NAME": "eth0", "MTU": 1500}, {"ID": "2", "NAME": "eth1"}]""", Json(result).GetProperty("records"));
	}

	/// <summary>The diagnostics and the trace of a set name the template each is about.</summary>
	[Fact]
	public void Run_CatalogWithTrace_NamesTheTemplates()
	{
		// Arrange
		using BundleWorkspace workspace = Catalog();
		workspace.AddSource("sizes.textextract", "textextract 2\nfield ID `\\d+` key\nfield MTU `\\d+` as int\nfield UNUSED `x`\nstate Start\n  match `{{ID}} mtu {{MTU}}$` then emit\n");
		workspace.AddSource("input.txt", "1 eth0\n1 mtu 1500\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show interfaces", Path.Combine(workspace.Source, "input.txt"), "--trace"]);

		// Assert
		result.AssertExitCode(0);
		JsonElement warning = Assert.Single(Json(result).GetProperty("diagnostics").EnumerateArray(), static item => item.GetProperty("code").GetString() == "TX0112");
		Assert.Equal("sizes", warning.GetProperty("source").GetString());
		Assert.Equal(
			["names", "names", "sizes", "sizes"],
			Json(result).GetProperty("trace").GetProperty("lines").EnumerateArray().Select(static line => line.GetProperty("source").GetString()));
	}

	/// <summary>A command that no entry of the catalog matches is a usage error that names the platform and the command.</summary>
	[Fact]
	public void Run_CatalogWithoutAMatch_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = Catalog();
		workspace.AddSource("input.txt", "x\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show version", Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Contains("'show version'", result.StandardError, StringComparison.Ordinal);
		Assert.Contains("'lab'", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>A catalog with an error, and an entry that names a missing template, fail the run with 1.</summary>
	/// <param name="catalog">The text of the catalog.</param>
	/// <param name="code">The code of the error.</param>
	[Theory]
	[InlineData("catalog 1\nentry `lab`\n", "TX2012")]
	[InlineData("catalog 1\nentry `lab` `show x` uses absent\n", "TX2014")]
	public void Run_BrokenCatalog_ExitsOne(string catalog, string code)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("index.textextract-catalog", catalog);
		workspace.AddSource("input.txt", "x\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show x", Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		result.AssertExitCode(1);
		Assert.Contains(Json(result).GetProperty("diagnostics").EnumerateArray(), item => item.GetProperty("code").GetString() == code);
	}

	/// <summary>A directory without a catalog is a usage error.</summary>
	[Fact]
	public void Run_DirectoryWithoutCatalog_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("input.txt", "x\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show x", Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("has no 'index.textextract-catalog' file", result.StandardError, StringComparison.Ordinal);
	}
}
