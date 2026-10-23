// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The log hygiene of the secret decoders, in the manner of <see cref="NetTillerLogHygieneTests"/>: no log message can carry a reference or a decoded value, the code that handles them logs nothing, and the types that hold
/// them have no generated <c>ToString</c> that would print them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SecretDecoderLogHygieneTests
{
	private static readonly string[] _decoderSources =
	[
		Path.Combine("Connections", "SecretDecoders.cs"),
		Path.Combine("Connections", "SecretDecoderValidator.cs"),
		"SecretDecoderBuilderExtensions.cs",
		"ISecretDecoder.cs",
	];

	[GeneratedRegex(@"reference|decoded|decoder|scheme|marker", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex DecoderLikePattern();

	[GeneratedRegex(@"\bILogger\b|\bNetTillerLog\b|\blogger\b|\bLogger\b|\.Log[A-Z]\w*\(", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex LoggingPattern();

	/// <summary>
	/// Verifies that no log message of the assembly has a parameter named like a reference, a decoded value, a decoder, a scheme or the marker: whatever is added later cannot log them either.
	/// </summary>
	[Fact]
	public void NoLogMessage_HasAParameterNamedLikeAReferenceOrADecodedValue()
	{
		// Arrange
		Regex decoderLike = DecoderLikePattern();
		List<string> offenders =
		[
			.. typeof(NetTillerLog).Assembly.GetTypes()
				.SelectMany(static type => type.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				.Where(static method => method.GetCustomAttribute<LoggerMessageAttribute>() is not null)
				.SelectMany(static method => method.GetParameters().Select(parameter => (Method: $"{method.DeclaringType!.Name}.{method.Name}", Parameter: parameter.Name ?? string.Empty)))
				.Where(pair => decoderLike.IsMatch(pair.Parameter))
				.Select(static pair => $"{pair.Method}({pair.Parameter})"),
		];

		// Act and Assert
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies, over the sources, that the code which parses references, calls decoders and composes them does not log: it never holds a logger, so it has nothing to log with.
	/// </summary>
	[Fact]
	public void TheSourcesThatHandleReferences_DoNotLog()
	{
		// Arrange
		string root = ContractSources.ProductDirectory;
		Regex logging = LoggingPattern();

		// Act
		List<string> missing = [.. _decoderSources.Where(source => !File.Exists(Path.Combine(root, source)))];
		List<string> offenders = [.. _decoderSources.Where(source => File.Exists(Path.Combine(root, source)) && logging.IsMatch(File.ReadAllText(Path.Combine(root, source))))];

		// Assert
		Assert.Empty(missing);
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies that no type of the decoder machinery is a record or a structure: a compiler-generated <c>ToString</c>, <c>Equals</c> or <c>GetHashCode</c> over a member would print or hash a reference or a decoded value.
	/// </summary>
	[Fact]
	public void TheTypesOfTheDecoderMachinery_AreNeitherRecordsNorStructures()
	{
		// Arrange
		Type[] machinery =
		[
			.. typeof(SecretDecoders).Assembly.GetTypes()
				.Where(static type => type.Name.StartsWith("SecretDecoder", StringComparison.Ordinal) || type.Name.StartsWith("SecretMember", StringComparison.Ordinal) || type == typeof(SecretDecoders))
				.Where(static type => !type.IsInterface && !type.IsEnum && !(type.IsAbstract && type.IsSealed)),
		];

		// Act and Assert
		Assert.NotEmpty(machinery);
		Assert.All(machinery, static type =>
		{
			Assert.False(type.IsValueType, $"{type.Name} is a structure.");
			Assert.Null(type.GetMethod("<Clone>$", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));
		});
	}
}
