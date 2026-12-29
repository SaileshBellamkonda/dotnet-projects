// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the intent text that policy judges: <c>netconf &lt;verb&gt; &lt;datastore&gt; &lt;target&gt;</c>, without any value of the request.</summary>
public sealed class NetConfIntentTextTests
{
	private static NetConfFilter Subtree(string xml) => new() { Subtree = xml };

	/// <summary>The target of a subtree filter is the local names of its top elements; without a filter, everything.</summary>
	/// <param name="subtree">The filter, or <see langword="null"/> for none.</param>
	/// <param name="target">The target.</param>
	[Theory]
	[InlineData(null, "*")]
	[InlineData("", "*")]
	[InlineData("<t:system xmlns:t=\"urn:secret-ns\" name=\"secret\"><user>secret</user></t:system>", "system")]
	[InlineData("<a/><b/><a/>", "a,b")]
	[InlineData("<a1/><a2/><a3/><a4/><a5/><a6/><a7/><a8/><a9/>", "a1,a2,a3,a4,a5,a6,a7,a8,*")]
	public void Subtree_NamesTheTopElements(string? subtree, string target) =>
		Assert.Equal($"netconf get-config running {target}", NetConfIntentText.Read("get-config", NetConfDatastore.Running, subtree is null ? null : Subtree(subtree)));

	/// <summary>An expression that does not clearly start at one named element is a read of everything.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="target">The target.</param>
	[Theory]
	[InlineData("/system/users[name='secret']", "system")]
	[InlineData("/t:system", "system")]
	[InlineData("//password", "*")]
	[InlineData("/a | /secret", "*")]
	[InlineData("/*", "*")]
	[InlineData("/a/../secret", "*")]
	[InlineData("/descendant::password", "*")]
	[InlineData("count(/a)", "*")]
	public void XPath_NamesTheFirstStep(string expression, string target) =>
		Assert.Equal($"netconf get running {target}", NetConfIntentText.Read("get", NetConfDatastore.Running, new() { XPath = expression }));

	/// <summary>No text of the request but element names is in the intent, whatever the request is.</summary>
	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fixed seed makes the same requests on every run.")]
	public void NoValue_IsEverInTheIntent()
	{
		Random random = new(12345);
		for (int run = 0; run < 200; run++)
		{
			string value = $"v{random.Next(1_000_000, 9_999_999)}";
			int name = random.Next(9);
			string xml = $"<a{name} k=\"{value}\" xmlns=\"urn:{value}\"><b>{value}</b></a{name}>";

			Assert.DoesNotContain(value, NetConfIntentText.Read("get", NetConfDatastore.Running, Subtree(xml)), StringComparison.Ordinal);
			Assert.DoesNotContain(value, NetConfIntentText.Read("get", NetConfDatastore.Running, new() { XPath = $"/a{name}[b='{value}']" }), StringComparison.Ordinal);
		}
	}

	/// <summary>The text is one line of at most 2048 characters.</summary>
	[Fact]
	public void TheText_IsBounded()
	{
		string xml = string.Concat(Enumerable.Range(0, 20).Select(static i => $"<n{i}{new string('x', 1000)}/>"));

		Assert.True(NetConfIntentText.Read("get", NetConfDatastore.Running, Subtree(xml)).Length <= 2048);
	}
}
