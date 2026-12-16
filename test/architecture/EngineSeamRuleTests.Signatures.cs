// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class EngineSeamRuleTests
{
	#region Public surface

	/// <summary>
	/// Negative and positive control for the signature rule: a public or protected signature that names a type of an <c>Internal</c> namespace (as a return type, a parameter, a property or field type, an event type, a generic
	/// argument, a base type, a constraint, in a delegate, in a constructor, by its simple name or fully qualified) is flagged once per member and name, in source order, while internal and private members, bodies and
	/// the types of other namespaces are not.
	/// </summary>
	[Fact]
	public void FindInternalTypesInPublicSignatures_ShouldFlagEverySignatureThatNamesAnInternalType()
	{
		// Arrange
		CSharpSourceFile dirty = CSharpSourceFile.Parse(
			"Probe/Seam.cs",
			"""
			namespace Probe.Seam
			{
				public static class Verbs
				{
					public static IBuilder AddThing(this IBuilder builder, Internal.Hidden option) => builder;
					public static Secret Make() => default!;
					public static List<Secret> Many() => [];
					public static void Fine(Action<Options> configure) { }
					public static Probe.Other.Internal.Qualified Far() => default!;
					public static Dictionary<Secret, Secret> Twice() => [];
					public static void Generic<T>() where T : Secret { }
					public static Buried Dig() => default!;
					internal static Secret Inside() => default!;
					private static Secret Own() => default!;
					public static void Body() { Secret value = new(); }
				}

				public class Options : Base<Secret>
				{
					public Options(Secret secret) { }
				}

				public class Holder
				{
					public Secret Value { get; set; }
					public event EventHandler<Secret>? Raised;
					public Secret Field;
					protected Secret Guarded() => default!;
					internal Secret Hidden() => default!;
					private Secret _own;
				}

				public delegate Secret Make2(int input);

				public delegate void Make3(Secret input);

				internal class Unseen { public Secret Open() => default!; }
			}

			namespace Probe.Seam.Internal
			{
				public sealed class Secret { }

				internal sealed class Hidden { }
			}

			namespace Probe.Seam.Internal.Sub
			{
				internal sealed class Buried { }
			}
			""");
		CSharpSourceFile clean = CSharpSourceFile.Parse(
			"Probe/Clean.cs",
			"""
			namespace Probe.Seam
			{
				public sealed class Options { public int Size { get; set; } public void Run(Action<Options> configure) { } }

				internal sealed class Wiring { public Secret Make() => default!; }
			}

			namespace Probe.Seam.Internal
			{
				internal sealed class Secret { }
			}
			""");

		// Act
		List<string> violations = EngineSeamRules.FindInternalTypesInPublicSignatures([dirty]);
		List<string> accepted = EngineSeamRules.FindInternalTypesInPublicSignatures([clean]);

		// Assert
		Assert.Equal(
			[
				"Probe/Seam.cs: Probe.Seam.Verbs.AddThing names the type Hidden of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Make names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Many names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Far names the type Probe.Other.Internal.Qualified of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Twice names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Generic names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Dig names the type Buried of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Options (base types) names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Options.#ctor names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Holder.Value names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Holder.Raised names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Holder.Field names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Holder.Guarded names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Make2 names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Make3 names the type Secret of an Internal namespace",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Negative control for the signature rule on the declarations the first fixture leaves out: the parameters of a positional record (the constructor and the property of each), an indexer by its type and by its parameters, an
	/// operator by its return type and by its operands, a conversion by its target and by its operand, a custom event and the constraint of a type parameter of a type are flagged once per member, in source order, while an internal
	/// indexer and a private event are not.
	/// </summary>
	[Fact]
	public void FindInternalTypesInPublicSignatures_ShouldCoverRecordsIndexersOperatorsConversionsEventsAndConstraints()
	{
		// Arrange
		CSharpSourceFile members = CSharpSourceFile.Parse(
			"Probe/Members.cs",
			"""
			namespace Probe.Seam
			{
				public sealed record ByCtor(Secret Left, int Right);

				public readonly record struct Spot(int X, Secret Where);

				public class Indexed
				{
					public Secret this[int index] => default!;
					internal Secret this[string key] => default!;
				}

				public class Keyed
				{
					public int this[Secret key, int count] => 0;
				}

				public class Ops
				{
					public static Secret operator -(Ops value) => default!;
					public static Ops operator +(Ops left, Secret right) => left;
					public static implicit operator Ops(Secret value) => default!;
					public static explicit operator Secret(Ops value) => default!;
					public event EventHandler<Secret> Custom { add { } remove { } }
					private event EventHandler<Secret> Hidden { add { } remove { } }
				}

				public class Constrained<T> where T : Secret { }
			}

			namespace Probe.Seam.Internal
			{
				public sealed class Secret { }
			}
			""");

		// Act
		List<string> violations = EngineSeamRules.FindInternalTypesInPublicSignatures([members]);

		// Assert
		Assert.Equal(
			[
				"Probe/Members.cs: Probe.Seam.ByCtor.#ctor names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.ByCtor.Left names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Spot.#ctor names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Spot.Where names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Indexed.this[] names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Keyed.this[] names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Ops.operator - names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Ops.operator + names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Ops.implicit operator Ops names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Ops.explicit operator Secret names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Ops.Custom names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Constrained`1 (base types) names the type Secret of an Internal namespace",
			],
			violations);
	}

	/// <summary>
	/// Verifies that a namespace is an <c>Internal</c> namespace by a whole segment of the exact case: a delegate of a namespace with an <c>Internal</c> segment is an internal type and a public signature that names it is flagged,
	/// as is a qualified name with an <c>Internal</c> segment in front of its last part; types of the namespaces <c>Internals</c>, <c>MyInternal</c> and <c>INTERNAL</c>, and qualified names through such a segment, are not.
	/// </summary>
	[Fact]
	public void FindInternalTypesInPublicSignatures_ShouldMatchTheInternalSegmentAsAWholeWordOfTheExactCase()
	{
		// Arrange
		CSharpSourceFile source = CSharpSourceFile.Parse(
			"Probe/Segments.cs",
			"""
			namespace Probe.Seam
			{
				public static class Api
				{
					public static Plain Plural() => default!;
					public static Suffixed Ending() => default!;
					public static Loud Shout() => default!;
					public static Probe.Other.Internals.Named Far1() => default!;
					public static Probe.Other.MyInternal.Named Far2() => default!;
					public static Probe.Other.INTERNAL.Named Far3() => default!;
					public static Hook Callback() => default!;
					public static Probe.Internal.Named Near() => default!;
				}
			}

			namespace Probe.Seam.Internals { public sealed class Plain { } }

			namespace Probe.Seam.MyInternal { public sealed class Suffixed { } }

			namespace Probe.Seam.INTERNAL { public sealed class Loud { } }

			namespace Probe.Seam.Internal { public delegate void Hook(); }
			""");

		// Act
		List<string> violations = EngineSeamRules.FindInternalTypesInPublicSignatures([source]);

		// Assert
		Assert.Equal(
			[
				"Probe/Segments.cs: Probe.Seam.Api.Callback names the type Hook of an Internal namespace",
				"Probe/Segments.cs: Probe.Seam.Api.Near names the type Probe.Internal.Named of an Internal namespace",
			],
			violations);
	}

	/// <summary>
	/// Verifies that no public or protected signature of a façade project names a type of its <c>Internal</c> namespace, so that the internals can change without a change of the public surface.
	/// </summary>
	/// <param name="projectPath">The repository-relative folder of the project.</param>
	[Theory]
	[InlineData(STEPS_PROJECT_PATH)]
	[InlineData(ACTIVITIES_PROJECT_PATH)]
	public void FacadeProjects_ShouldNameNoInternalTypeInAPublicSignature(string projectPath)
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		IReadOnlyList<CSharpSourceFile> sources = Sources(root, projectPath);

		// Act
		List<string> violations = EngineSeamRules.FindInternalTypesInPublicSignatures(sources);

		// Assert
		Assert.Contains(sources, static source => source.RelativePath.Contains("/Internal/", StringComparison.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Public signatures that name a type of an Internal namespace", violations));
	}

	/// <summary>
	/// Negative and positive control for the extension block tripwire: every C# 14 extension block is flagged, with the type that holds it and its line, in file order and source order, because neither surface rule reads the
	/// members of such a block; a classic extension method, a type, a property and a method that are named <c>extension</c>, and an identifier of that name in a body are not.
	/// </summary>
	[Fact]
	public void FindExtensionBlocks_ShouldFlagEveryExtensionBlockAndNothingThatOnlyLooksLikeOne()
	{
		// Arrange
		CSharpSourceFile verbs = CSharpSourceFile.Parse(
			"Probe/Verbs.cs",
			"""
			namespace Probe.Seam
			{
				public static class Verbs
				{
					public static int Old(this string value) => value.Length;

					extension(IBuilder builder)
					{
						public IBuilder AddThing() => builder;
					}
				}
			}
			""");
		CSharpSourceFile other = CSharpSourceFile.Parse(
			"Probe/Other.cs",
			"""
			namespace Probe.Seam;

			public static class Other
			{
				public static void Fine() { }

				extension<T>(List<T> items) where T : class
				{
					public int Total => items.Count;
				}

				extension(Dictionary<string, int>)
				{
					public static int Zero => 0;
				}
			}
			""");
		CSharpSourceFile clean = CSharpSourceFile.Parse(
			"Probe/Clean.cs",
			"""
			namespace Probe.Seam
			{
				public static class Extension
				{
					public static int Twice(this int value) => value * 2;

					public static int extension => 1;

					public static void extension(int value) { }

					public static int Call() { int extension = 2; return extension + 1; }
				}

				public sealed class Holder
				{
					public string extension { get; set; } = "";
				}
			}
			""");

		// Act
		List<string> flagged = EngineSeamRules.FindExtensionBlocks([verbs, other]);
		List<string> accepted = EngineSeamRules.FindExtensionBlocks([clean]);
		List<string> reversed = EngineSeamRules.FindExtensionBlocks([other, verbs]);

		// Assert
		Assert.Equal(
			[
				"Probe/Verbs.cs: Probe.Seam.Verbs declares an extension block at line 7, which the surface pin and the signature check do not read",
				"Probe/Other.cs: Probe.Seam.Other declares an extension block at line 7, which the surface pin and the signature check do not read",
				"Probe/Other.cs: Probe.Seam.Other declares an extension block at line 12, which the surface pin and the signature check do not read",
			],
			flagged);
		Assert.Empty(accepted);
		Assert.Equal(
			[
				"Probe/Other.cs: Probe.Seam.Other declares an extension block at line 7, which the surface pin and the signature check do not read",
				"Probe/Other.cs: Probe.Seam.Other declares an extension block at line 12, which the surface pin and the signature check do not read",
				"Probe/Verbs.cs: Probe.Seam.Verbs declares an extension block at line 7, which the surface pin and the signature check do not read",
			],
			reversed);
	}

	/// <summary>
	/// Verifies that none of the assemblies whose public surface is pinned (the step layer, the activity layer and the contribution types of the core) declares an extension block, whose members the pin and the signature check
	/// cannot see: a public verb written in such a block would escape both.
	/// </summary>
	[Fact]
	public void PinnedAssemblies_ShouldHoldNoExtensionBlock()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		CSharpSourceFile[] sources =
		[
			.. Sources(root, STEPS_PROJECT_PATH),
			.. Sources(root, ACTIVITIES_PROJECT_PATH),
			.. ContributionFiles.Select(path => CSharpSourceFile.Load(root, path)),
		];

		// Act
		List<string> blocks = EngineSeamRules.FindExtensionBlocks(sources);

		// Assert
		Assert.NotEmpty(sources);
		Assert.True(blocks.Count == 0, ViolationMessage.Describe("Extension blocks in an assembly whose public surface is pinned", blocks));
	}

	#endregion
}
