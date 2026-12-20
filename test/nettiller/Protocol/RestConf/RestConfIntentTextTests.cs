// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the one-line intent that policies, approval hooks, write gates and the audit read. The paths follow RFC 8040 section 3.5.3, the equivalence of two encodings of one path RFC 3986 section 6.2.2 and the targets of
/// the edits RFC 8072 section 2.4; the shape of the line is that of <see cref="DeviceIntentText"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfIntentTextTests
{
	private const string CANARY = "canary";

	private const string OPERATIONAL = "ietf-datastores:operational";

	private static readonly HttpMethod[] _methods = [HttpMethod.Get, HttpMethod.Put, HttpMethod.Patch, HttpMethod.Post, HttpMethod.Delete];

	private static void Refused(Func<string> create)
	{
		ArgumentException refusal = Assert.ThrowsAny<ArgumentException>(create);
		Assert.DoesNotContain(CANARY, refusal.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the line of each method: the verb is the method in lower case and the target the data resource.
	/// </summary>
	[Fact]
	public void ForData_NamesTheMethodAndTheDataResource()
	{
		// Act
		string[] lines = [.. _methods.Select(static method => RestConfIntentText.ForData(method, datastore: null, "ietf-interfaces:interfaces/interface=ge-0%2F0"))];

		// Assert
		Assert.Equal(
			[
				"restconf get /data/ietf-interfaces:interfaces/interface=ge-0%2F0",
				"restconf put /data/ietf-interfaces:interfaces/interface=ge-0%2F0",
				"restconf patch /data/ietf-interfaces:interfaces/interface=ge-0%2F0",
				"restconf post /data/ietf-interfaces:interfaces/interface=ge-0%2F0",
				"restconf delete /data/ietf-interfaces:interfaces/interface=ge-0%2F0",
			],
			lines);
		Assert.All(lines, static line => Assert.True(DeviceIntentText.IsValid(line)));
	}

	/// <summary>
	/// Verifies the datastore itself and the datastore resources of RFC 8527 section 3.1.
	/// </summary>
	[Fact]
	public void ForData_OfADatastore_NamesIt()
	{
		Assert.Equal("restconf get /data", RestConfIntentText.ForData(HttpMethod.Get, datastore: null, string.Empty));
		Assert.Equal($"restconf get /ds/{OPERATIONAL}", RestConfIntentText.ForData(HttpMethod.Get, OPERATIONAL, string.Empty));
		Assert.Equal($"restconf get /ds/{OPERATIONAL}/a:b", RestConfIntentText.ForData(HttpMethod.Get, OPERATIONAL, "a:b"));
	}

	/// <summary>
	/// Verifies that spellings that name one resource give one line, so a rule on the path cannot be passed by writing the path in another way.
	/// </summary>
	/// <param name="path">A spelling.</param>
	/// <param name="expected">The target of the line.</param>
	[Theory]
	[InlineData("a:b/c=ge-0%2f0", "/data/a:b/c=ge-0%2F0")]
	[InlineData("a:b/c=%67%65%2D0", "/data/a:b/c=ge-0")]
	[InlineData("a:b/c=%41%7a%30%2e%5F%7E", "/data/a:b/c=Az0._~")]
	[InlineData("a:b/c=%2C,%3d,%25%32", "/data/a:b/c=%2C,%3D,%252")]
	[InlineData("a:b/a:c/d:e/d:f=k/a:g", "/data/a:b/c/d:e/f=k/a:g")]
	public void ForData_WritesOneResourceInOneWay(string path, string expected) => Assert.Equal($"restconf delete {expected}", RestConfIntentText.ForData(HttpMethod.Delete, datastore: null, path));

	/// <summary>
	/// Verifies that a path or a datastore that could name something else than it shows is refused without repeating it.
	/// </summary>
	/// <param name="path">The path.</param>
	[Theory]
	[InlineData("a:b?canary=1")]
	[InlineData("a:b#canary")]
	[InlineData("a:b/../canary")]
	[InlineData("a:b/c=canary%0A")]
	[InlineData("a:b/c=canary value")]
	[InlineData("canary")]
	public void ForData_OfAPathThatIsNotOne_IsRefused(string path)
	{
		Refused(() => RestConfIntentText.ForData(HttpMethod.Get, datastore: null, path));
		Refused(() => RestConfIntentText.ForData(HttpMethod.Get, path, string.Empty));
	}

	/// <summary>
	/// Verifies that a line over the bound is refused rather than cut, because a cut line would name another resource.
	/// </summary>
	[Fact]
	public void ForData_OfALineOverTheBound_IsRefused()
	{
		// Arrange
		string path = $"a:b{string.Concat(Enumerable.Repeat($"/{CANARY}", 290))}";

		// Act and Assert
		Assert.True(path.Length <= 2048);
		Refused(() => RestConfIntentText.ForData(HttpMethod.Delete, datastore: null, path));
	}

	/// <summary>
	/// Verifies the line of an operation invocation (RFC 8040 section 4.4.2).
	/// </summary>
	[Fact]
	public void ForOperation_NamesTheOperationResource() => Assert.Equal("restconf post /operations/example-ops:reboot", RestConfIntentText.ForOperation("example-ops:reboot"));

	/// <summary>
	/// Verifies which texts name an operation: a module and a name, nothing else.
	/// </summary>
	/// <param name="value">The text.</param>
	/// <param name="isOperation">Whether it names one.</param>
	[Theory]
	[InlineData("example-ops:reboot", true)]
	[InlineData("a:b", true)]
	[InlineData("reboot", false)]
	[InlineData("a:b/c", false)]
	[InlineData("a:b=c", false)]
	[InlineData("a:b?c", false)]
	[InlineData("a:..", false)]
	[InlineData("a:b\n", false)]
	[InlineData("", false)]
	[InlineData(null, false)]
	public void IsOperation_TakesAModuleAndAName(string? value, bool isOperation) => Assert.Equal(isOperation, RestConfIntentText.IsOperation(value));

	/// <summary>
	/// Verifies that an operation name over the segment bound is not one and that a text that is not one is refused.
	/// </summary>
	[Fact]
	public void ForOperation_OfAnotherText_IsRefused()
	{
		Assert.False(RestConfIntentText.IsOperation($"a:{new string('b', 255)}"));
		Refused(static () => RestConfIntentText.ForOperation($"a:{CANARY}/b"));
	}

	/// <summary>
	/// Verifies that an edit of a YANG Patch is written as the method that has the same effect (RFC 8072 section 2.5), so a rule on a method also judges the edit that does the same.
	/// </summary>
	/// <param name="edit">The operation of the edit.</param>
	/// <param name="verb">The verb of the line.</param>
	[Theory]
	[InlineData(RestConfEditOperation.Create, "post")]
	[InlineData(RestConfEditOperation.Insert, "post")]
	[InlineData(RestConfEditOperation.Merge, "patch")]
	[InlineData(RestConfEditOperation.Replace, "put")]
	[InlineData(RestConfEditOperation.Move, "put")]
	[InlineData(RestConfEditOperation.Delete, "delete")]
	[InlineData(RestConfEditOperation.Remove, "delete")]
	public void ForEdit_NamesTheMethodWithTheSameEffect(RestConfEditOperation edit, string verb) =>
		Assert.Equal($"restconf {verb} /data/a:b/c=1", RestConfIntentText.ForEdit(edit, datastore: null, "a:b", "/c=1"));

	/// <summary>
	/// Verifies the targets of RFC 8072 section 2.4: below the target resource, <c>/</c> for the resource itself, and from the data resource when the patch is on the datastore.
	/// </summary>
	/// <param name="path">The path of the request.</param>
	/// <param name="target">The target of the edit.</param>
	/// <param name="expected">The target of the line.</param>
	[Theory]
	[InlineData("a:b/c=1", "/", "/data/a:b/c=1")]
	[InlineData("a:b/c=1", "/d/e:f", "/data/a:b/c=1/d/e:f")]
	[InlineData("", "/a:b/c=ge-0%2f0", "/data/a:b/c=ge-0%2F0")]
	public void ForEdit_JoinsTheTargetToTheResource(string path, string target, string expected) =>
		Assert.Equal($"restconf patch {expected}", RestConfIntentText.ForEdit(RestConfEditOperation.Merge, datastore: null, path, target));

	/// <summary>
	/// Verifies that a target that is not one is refused without repeating it.
	/// </summary>
	/// <param name="path">The path of the request.</param>
	/// <param name="target">The target of the edit.</param>
	[Theory]
	[InlineData("a:b", "")]
	[InlineData("a:b", "canary")]
	[InlineData("a:b", "//canary")]
	[InlineData("a:b", "/canary/")]
	[InlineData("a:b", "/../canary")]
	[InlineData("a:b", "/canary?x=1")]
	[InlineData("a:b", "/c=canary%0D")]
	[InlineData("", "/")]
	[InlineData("", "/canary")]
	public void ForEdit_OfATargetThatIsNotOne_IsRefused(string path, string target) =>
		Refused(() => RestConfIntentText.ForEdit(RestConfEditOperation.Delete, datastore: null, path, target));

	/// <summary>
	/// Verifies that an operation that is not defined is refused.
	/// </summary>
	[Fact]
	public void ForEdit_OfAnUnknownOperation_IsRefused() => Refused(static () => RestConfIntentText.ForEdit((RestConfEditOperation)99, datastore: null, "a:b", "/"));
}
