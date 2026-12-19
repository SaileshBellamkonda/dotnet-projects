// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of what the token bucket adds to the resilience package: no package of its own (the bucket is made on the clock of the container, with neither the rate limiting library of the framework nor a resilience library), and a public surface
/// of exactly the verbs and the options.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenBucketPackageTests
{
	private const string PACKAGE_ASSEMBLY = "GoldBull.NetTiller.Resilience";

	/// <summary>
	/// Verifies that the package depends on the core and on nothing else: no rate limiting library and no resilience library.
	/// </summary>
	[Fact]
	public void Package_ShouldResolveOnlyTheCore()
	{
		// Arrange
		string dependencyFile = Path.Combine(AppContext.BaseDirectory, $"{typeof(TokenBucketPackageTests).Assembly.GetName().Name}.deps.json");
		using JsonDocument document = JsonDocument.Parse(File.ReadAllText(dependencyFile));

		// Act
		JsonElement target = document.RootElement.GetProperty("targets").EnumerateObject().Single().Value;
		JsonProperty package = target.EnumerateObject().Single(static library => library.Name.StartsWith(PACKAGE_ASSEMBLY + "/", StringComparison.Ordinal));
		string[] dependencies = [.. package.Value.GetProperty("dependencies").EnumerateObject().Select(static dependency => dependency.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["GoldBull.NetTiller.Core"], dependencies);
	}

	/// <summary>
	/// Verifies that the public types of the folder of the token bucket are exactly the verbs and the options, so that the guard, the validator and the record of the registrations stay internal and nothing is made public by accident.
	/// </summary>
	[Fact]
	public void TokenBucketFolder_ShouldExportExactlyTheVerbsAndTheOptions()
	{
		// Arrange
		Assembly assembly = typeof(TokenBucketOptions).Assembly;

		// Act
		string[] exported = [.. assembly.GetExportedTypes().Where(static type => string.Equals(type.Namespace, "GoldBull.NetTiller.Resilience.TokenBucket", StringComparison.Ordinal)).Select(static type => type.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["TokenBucketBuilderExtensions", "TokenBucketOptions", "TokenBucketProtocolLimit", "TokenBucketProtocolOptions"], exported);
	}
}
