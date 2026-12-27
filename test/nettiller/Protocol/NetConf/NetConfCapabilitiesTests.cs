// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Drivers;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the typed view of a capability list. The URIs are those of RFC 6241 sections 8.1 to 8.9, written out so that the test does not depend on the constants of the package.
/// </summary>
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "A capability URI is compared as text, character by character.")]
public sealed class NetConfCapabilitiesTests
{
	private const string PREFIX = "urn:ietf:params:netconf:capability:";

	private const string BASE_11 = "urn:ietf:params:netconf:base:1.1";

	private static NetConfCapabilities View(params string[] uris) => NetConfCapabilities.From(uris, 7);

	/// <summary>Verifies that each capability is recognised by its exact URI: RFC 6241 sections 8.1 to 8.9.</summary>
	/// <param name="uri">The URI.</param>
	/// <param name="flag">The member it sets.</param>
	[Theory]
	[InlineData(BASE_11, nameof(NetConfCapabilities.SupportsBase11))]
	[InlineData(PREFIX + "writable-running:1.0", nameof(NetConfCapabilities.SupportsWritableRunning))]
	[InlineData(PREFIX + "candidate:1.0", nameof(NetConfCapabilities.SupportsCandidate))]
	[InlineData(PREFIX + "confirmed-commit:1.1", nameof(NetConfCapabilities.SupportsConfirmedCommit))]
	[InlineData(PREFIX + "rollback-on-error:1.0", nameof(NetConfCapabilities.SupportsRollbackOnError))]
	[InlineData(PREFIX + "validate:1.1", nameof(NetConfCapabilities.SupportsValidate))]
	[InlineData(PREFIX + "startup:1.0", nameof(NetConfCapabilities.SupportsStartup))]
	[InlineData(PREFIX + "url:1.0?scheme=file,ftp", nameof(NetConfCapabilities.SupportsUrl))]
	[InlineData(PREFIX + "xpath:1.0", nameof(NetConfCapabilities.SupportsXPath))]
	public void From_SetsTheMemberOfTheUri(string uri, string flag)
	{
		NetConfCapabilities view = View(uri);

		string[] set = [.. typeof(NetConfCapabilities).GetProperties().Where(property => property.PropertyType == typeof(bool) && (bool)property.GetValue(view)!).Select(static property => property.Name)];
		Assert.Equal([flag], set);
		Assert.True(view.Has(uri));
		Assert.Equal(7u, view.SessionId);
	}

	/// <summary>Verifies that a near miss and an older revision set nothing: they stay opaque features.</summary>
	/// <param name="uri">The URI.</param>
	[Theory]
	[InlineData(PREFIX + "confirmed-commit:1.0")]
	[InlineData(PREFIX + "validate:1.0")]
	[InlineData(PREFIX + "Candidate:1.0")]
	[InlineData(PREFIX + "candidate:1.0x")]
	[InlineData("urn:example:vendor-thing")]
	public void From_KeepsAnUnknownUriAsItIs(string uri)
	{
		NetConfCapabilities view = View(uri);

		Assert.Equal([uri], view.Capabilities);
		Assert.False(view.SupportsConfirmedCommit || view.SupportsValidate || view.SupportsCandidate);
	}

	/// <summary>Verifies that white space around a URI is dropped, duplicates collapse and parameters are not compared.</summary>
	[Fact]
	public void From_TrimsAndCollapses()
	{
		NetConfCapabilities view = View($"\n  {BASE_11}\n ", BASE_11, "  ", "urn:example:a?x=1");

		Assert.Equal([BASE_11, "urn:example:a?x=1"], view.Capabilities);
		Assert.True(view.Has("urn:example:a"));
		Assert.False(view.Has("urn:example"));
		Assert.False(view.Truncated);
	}

	/// <summary>Verifies the bounds of the endpoint information of Core: 512 entries of 256 characters. The flags still see what was cut.</summary>
	[Fact]
	public void From_BoundsTheList_AndStillSeesEveryCapability()
	{
		NetConfCapabilities view = View([.. Enumerable.Range(0, 600).Select(static i => $"urn:example:{i}:{new string('x', 300)}"), PREFIX + "candidate:1.0"]);

		Assert.Equal(512, view.Capabilities.Count);
		Assert.All(view.Capabilities, static uri => Assert.InRange(uri.Length, 1, 256));
		Assert.True(view.Truncated);
		Assert.True(view.SupportsCandidate);
	}

	/// <summary>Verifies that the module parameters become models, also of a URI longer than the bound of the list.</summary>
	[Fact]
	public void From_ReadsTheModules()
	{
		string space = "urn:example:" + new string('n', 300);
		NetConfCapabilities view = View($"{space}?revision=2026-01-31&module=ex-system&features=a,b", "urn:example:other?module=ex-other", "urn:example:none?revision=2026-01-01");

		Assert.Equal([new NetConfModule("ex-system", space[..256], "2026-01-31"), new NetConfModule("ex-other", "urn:example:other", null)], view.Models);
		Assert.True(view.Truncated);
	}

	/// <summary>
	/// Verifies the commit model: a candidate configuration (section 8.3) that all sessions share, confirmed with <c>:confirmed-commit</c> (section 8.4), checked with <c>:validate</c> (section 8.6), with locks (section
	/// 7.5); without a candidate an edit takes effect at once (section 7.2).
	/// </summary>
	[Fact]
	public void TheEndpointInfo_CarriesTheCommitModelAsOpaqueText()
	{
		NetConfCapabilities candidate = View(PREFIX + "candidate:1.0", PREFIX + "confirmed-commit:1.1", PREFIX + "validate:1.1");
		NetConfCapabilities running = View(PREFIX + "writable-running:1.0", PREFIX + "validate:1.1", PREFIX + "confirmed-commit:1.1");

		Assert.Equal((CommitModel.Candidate, CommitFeatures.Confirmed | CommitFeatures.Check), candidate.Commit);
		Assert.Equal((CommitModel.Immediate, CommitFeatures.None), running.Commit);

		DeviceEndpointInfo info = candidate.ToEndpointInfo();
		Assert.Equal(candidate.Capabilities, info.Capabilities);
		Assert.Equal("7", info.Attributes["netconf-session-id"]);
		Assert.Equal("Candidate", info.Attributes["netconf-commit-model"]);
		Assert.Equal("Confirmed, Check", info.Attributes["netconf-commit-features"]);
		Assert.Equal("Shared", info.Attributes["netconf-candidate-lifetime"]);
		Assert.Equal("true", info.Attributes["netconf-locking"]);
		Assert.Equal("Immediate", running.ToEndpointInfo().Attributes["netconf-commit-model"]);
		Assert.False(running.ToEndpointInfo().Attributes.ContainsKey("netconf-candidate-lifetime"));
		Assert.False(info.Truncated);
	}
}
