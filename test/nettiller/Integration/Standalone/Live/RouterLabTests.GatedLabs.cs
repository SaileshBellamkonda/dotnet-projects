// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.Standalone;

public sealed partial class RouterLabTests
{
	/// <summary>
	/// Verifies that each Gated lab is one node of its vendor kind on a local tag (no registry host in it, since no registry serves the image), with the kind's own launch command, no added capability, and no peer and no link.
	/// </summary>
	/// <param name="family">The lab.</param>
	/// <param name="kind">The containerlab kind of the node.</param>
	[Theory]
	[InlineData("arista_eos", "arista_ceos")]
	[InlineData("cisco_ios", "cisco_iol")]
	public void Topology_OfAGatedLab_IsOneNodeOfTheVendorKindOnALocalTag(string family, string kind)
	{
		// Act
		ContainerLabNode node = TopologyOf(family).Nodes[RouterLab.NODE];

		// Assert
		Assert.Equal(kind, node.Kind);
		Assert.Matches(@"^nt-it-[a-z]+:[a-z0-9._-]+$", node.Image);
		Assert.Null(node.Cmd);
		Assert.Empty(node.CapAdd);
		Assert.Empty(TopologyOf(family).Links);
	}

	/// <summary>Verifies that the image of a Gated lab is the default local tag unless its environment variable names another, and that an unset or empty variable selects the default.</summary>
	/// <param name="lab">The lab: <c>ceos</c> or <c>iol</c>.</param>
	/// <param name="configured">The value of the variable, or <see langword="null"/> when it is not set.</param>
	[Theory]
	[InlineData("ceos", null)]
	[InlineData("ceos", "")]
	[InlineData("ceos", "example.com/ceos:4.99")]
	[InlineData("iol", null)]
	[InlineData("iol", "")]
	[InlineData("iol", "example.com/iol:17.99")]
	public void ResolveImageReference_OfAGatedLab_IsTheOverrideOrTheLocalDefault(string lab, string? configured)
	{
		// Arrange
		bool ceos = lab == "ceos";
		string variable = ceos ? CeosRouterLab.IMAGE_VARIABLE : IolRouterLab.IMAGE_VARIABLE;
		string defaultImage = ceos ? CeosRouterLab.DEFAULT_IMAGE : IolRouterLab.DEFAULT_IMAGE;
		string? asked = null;
		Func<Func<string, string?>, string> resolve = ceos ? CeosRouterLab.ResolveImageReference : IolRouterLab.ResolveImageReference;

		// Act
		string image = resolve(name =>
		{
			asked = name;
			return configured;
		});

		// Assert
		Assert.Equal(string.IsNullOrEmpty(configured) ? defaultImage : configured, image);
		Assert.Equal(variable, asked);
		Assert.Equal(["NETTILLER_IT_CEOS_IMAGE", "NETTILLER_IT_IOL_IMAGE"], new[] { CeosRouterLab.IMAGE_VARIABLE, IolRouterLab.IMAGE_VARIABLE });
	}

	/// <summary>Verifies that a local-only resolution uses an image that is present, and that one that is absent is unavailable with a reason that names the image and holds the instructions; the resolution has no way to pull.</summary>
	/// <param name="present">Whether the image is in the local store.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ResolveLocal_IsAvailableExactlyWhenTheImageIsPresent(bool present)
	{
		// Act
		LiveImageResolution resolution = await LiveImage.ResolveLocalAsync("nt-it-example:local", "Import it with docker import.", (_, _) => Task.FromResult(present), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(present, resolution.IsAvailable);
		Assert.Equal(present, resolution.UnavailableReason is null);
		if (!present)
		{
			Assert.Contains("'nt-it-example:local' is not in the local image store", resolution.UnavailableReason, StringComparison.Ordinal);
			Assert.Contains("never pulled", resolution.UnavailableReason, StringComparison.Ordinal);
			Assert.Contains("Import it with docker import.", resolution.UnavailableReason, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies the skip rule of a Gated lab: an image that is absent from the local store skips the tests of the class with the tag, the instructions to put the image there and the variable that names another tag, and the
	/// lab is never deployed.
	/// </summary>
	/// <param name="lab">The lab: <c>ceos</c> or <c>iol</c>.</param>
	/// <param name="instructions">A part of the instructions that the skip reason must hold.</param>
	[Theory]
	[InlineData("ceos", "docker import")]
	[InlineData("iol", "vrnetlab")]
	public async Task RequireAsync_OfAGatedLabWhoseImageIsAbsent_SkipsWithTheInstructionsAndNeverDeploys(string lab, string instructions)
	{
		// Arrange
		FakeEnvironment environment = new(_engine, OTHER_KERNEL, hostOverride: null);
		await using GatedRouterLab gated = GatedLab(lab, environment, imagePresent: false);

		// Act
		// Record.ExceptionAsync would hand the skip to the test runner, which would report this test as skipped: the skip is caught by its type.
		SkipException? skip = null;
		try
		{
			_ = await gated.RequireAsync();
		}
		catch (SkipException ex)
		{
			skip = ex;
		}

		// Assert
		Assert.NotNull(skip);
		Assert.Contains($"'{gated.Image}' is not in the local image store", skip.Message, StringComparison.Ordinal);
		Assert.Contains(instructions, skip.Message, StringComparison.Ordinal);
		Assert.Contains(gated.ImageVariable, skip.Message, StringComparison.Ordinal);
		Assert.Equal(0, environment.Deploys);
	}

	/// <summary>Verifies the other half of the rule: an image that is present but whose lab cannot be deployed fails every test of the class with the same failure, from one deploy, and is not a skip.</summary>
	/// <param name="lab">The lab: <c>ceos</c> or <c>iol</c>.</param>
	[Theory]
	[InlineData("ceos")]
	[InlineData("iol")]
	public async Task RequireAsync_OfAGatedLabWhoseImageIsPresentButDeployFails_FailsEveryCallFromOneDeploy(string lab)
	{
		// Arrange
		FakeEnvironment environment = new(_engine, OTHER_KERNEL, hostOverride: null);
		await using GatedRouterLab gated = GatedLab(lab, environment, imagePresent: true);

		// Act
		XunitException first = await Assert.ThrowsAsync<XunitException>(gated.RequireAsync);
		XunitException second = await Assert.ThrowsAsync<XunitException>(gated.RequireAsync);

		// Assert
		Assert.Same(first, second);
		Assert.Contains(FakeEnvironment.DEPLOY_FAILURE, first.Message, StringComparison.Ordinal);
		Assert.Equal(1, environment.Deploys);
		Assert.StartsWith("deploy clab-nt-live-", environment.Steps[1], StringComparison.Ordinal);
	}

	/// <summary>Verifies that no Docker engine skips a Gated lab before its image is even looked for.</summary>
	[Fact]
	public async Task RequireAsync_OfAGatedLabWhenNoEngineAnswers_SkipsWithoutLookingForTheImage()
	{
		// Arrange
		FakeEnvironment environment = new(_noEngine, OTHER_KERNEL, hostOverride: null);
		int lookups = 0;
		await using CeosRouterLab gated = new(environment.Build())
		{
			ImageExists = (_, _) =>
			{
				lookups++;
				return Task.FromResult(true);
			},
		};

		// Act
		SkipException? skip = null;
		try
		{
			_ = await gated.RequireAsync();
		}
		catch (SkipException ex)
		{
			skip = ex;
		}

		// Assert
		Assert.NotNull(skip);
		Assert.EndsWith(_noEngine.Reason!, skip.Message, StringComparison.Ordinal);
		Assert.Equal(0, lookups);
		Assert.Equal(0, environment.Deploys);
	}

	/// <summary>
	/// Verifies the shape of the two templated commands that the Gated rows read on the real nodes, on text that has the shape the templates of the Arista pack and of the Cisco pack describe: the records carry the lower-case field names the rows read
	/// (<c>hostname</c>; <c>interface</c>, <c>ip_address</c>, <c>status</c>, <c>proto</c>). The text is written here from the templates, not captured from a device.
	/// </summary>
	[Fact]
	public void Templates_OfTheGatedRows_ParseTextOfTheirShapeIntoTheFieldsTheRowsRead()
	{
		// Arrange
		ICliOutputParser parser = GatedRouterLab.Parser;
		string hostname = "Hostname: r1\nFQDN:     r1\n";
		string brief = "Interface              IP-Address      OK? Method Status                Protocol\nEthernet0/0            unassigned      YES unset  up                    up\nLoopback96             192.0.2.96      YES manual up                    up\n";

		// Act
		ParseOutcome hostnameOutcome = parser.TryParse(CeosRouterLab.DEVICE_TYPE, "show hostname", hostname, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome briefOutcome = parser.TryParse(IolRouterLab.DEVICE_TYPE, "show ip interface brief", brief, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, hostnameOutcome.Status);
		Assert.Equal("r1", Assert.Single(hostnameOutcome.Records).Values["hostname"]);
		Assert.Equal(ParseStatus.Parsed, briefOutcome.Status);
		IReadOnlyDictionary<string, string> loopback = Assert.Single(briefOutcome.Records, static record => record.Values["interface"] == "Loopback96").Values;
		Assert.Equal(["192.0.2.96", "up", "up"], [loopback["ip_address"], loopback["status"], loopback["proto"]]);
	}

	private static GatedRouterLab GatedLab(string lab, FakeEnvironment environment, bool imagePresent)
	{
		Func<string, CancellationToken, Task<bool>> exists = (_, _) => Task.FromResult(imagePresent);
		return lab == "ceos" ? new CeosRouterLab(environment.Build()) { ImageExists = exists } : new IolRouterLab(environment.Build()) { ImageExists = exists };
	}
}
