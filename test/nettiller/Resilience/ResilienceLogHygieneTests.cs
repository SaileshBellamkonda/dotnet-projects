// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of the log messages of the resilience package as a whole: which messages exist, with which ids and levels, that every template is fixed text, that no message takes an exception, that the messages of the guards take numbers only and are never named like device text or
/// a secret, and that the block is free and holds every id. They judge every <c>[LoggerMessage]</c> method of the assembly, so a message that is added later and breaks a rule fails here. They repeat for the package the rules that the hygiene tests of NetTiller.Core hold for the library.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ResilienceLogHygieneTests
{
	private const BindingFlags LOG_METHOD_FLAGS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

	/// <summary>The messages as they are pinned, in the order of the id: the type that writes it, the method, the id and the level. A message is added here, never edited in place.</summary>
	private static readonly (string Type, string Method, int Id, LogLevel Level)[] _pinned =
	[
		("ConnectRetryTelemetry", "ConnectRetrying", 14000, LogLevel.Debug),
		("TokenBucketTelemetry", "TableSaturated", 14001, LogLevel.Warning),
		("CircuitBreakerTelemetry", "CircuitOpened", 14002, LogLevel.Warning),
		("CircuitBreakerTelemetry", "CircuitClosed", 14003, LogLevel.Information),
		("CircuitBreakerTelemetry", "CircuitUntracked", 14004, LogLevel.Warning),
		("LockoutTelemetry", "PairLocked", 14005, LogLevel.Warning),
		("LockoutTelemetry", "TableFull", 14006, LogLevel.Warning),
	];

	/// <summary>Names that the rule for Information or above must refuse, and names it must accept.</summary>
	private static readonly string[] _refusedNames = ["host", "maxKeys", "tokens", "reason", "deviceKey", "userName", "commandText"];

	private static readonly string[] _acceptedNames = ["capacity", "failureThreshold", "cooldownMs", "maxRefusals"];

	private static readonly Regex _placeholder = PlaceholderPattern();

	private static readonly Regex _pascalCase = PascalCasePattern();

	private static readonly Regex _forbiddenAtInformation = ForbiddenAtInformationPattern();

	private static readonly Regex _secretLike = SecretLikePattern();

	[GeneratedRegex(@"\{([^{}]*)\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PlaceholderPattern();

	[GeneratedRegex(@"^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PascalCasePattern();

	[GeneratedRegex(@"secret|password|passphrase|credential|token|key|command|output|banner|prompt|config|text|line|response|message|reason|detail|host|address|user|payload|data", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ForbiddenAtInformationPattern();

	[GeneratedRegex(@"secret|password|passphrase|credential|token|private|passwd", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex SecretLikePattern();

	/// <summary>One <c>[LoggerMessage]</c> method with the values of its attribute.</summary>
	private sealed record LogMessage(string Type, string Method, int EventId, string? EventName, LogLevel Level, string? Message, ParameterInfo[] Parameters, MethodInfo Info)
	{
		public string Name => $"{Type}.{Method}";

		/// <summary>The parameters the template can reference: everything but the logger.</summary>
		public IEnumerable<ParameterInfo> TemplateParameters => Parameters.Where(static parameter => parameter.ParameterType != typeof(ILogger));
	}

	private static List<LogMessage> Messages() =>
	[
		.. typeof(ResilienceLogBlock).Assembly.GetTypes()
			.SelectMany(static type => type.GetMethods(LOG_METHOD_FLAGS))
			.Select(static method => (Method: method, Attribute: method.GetCustomAttribute<LoggerMessageAttribute>()))
			.Where(static pair => pair.Attribute is not null)
			.Select(static pair => new LogMessage(pair.Method.DeclaringType!.Name, pair.Method.Name, pair.Attribute!.EventId, pair.Attribute.EventName, pair.Attribute.Level, pair.Attribute.Message, pair.Method.GetParameters(), pair.Method))
			.OrderBy(static message => message.EventId),
	];

	/// <summary>
	/// Verifies that the scan sees exactly the seven messages of the package, with the pinned writer, method, id and level, so a message that is added, removed, renamed or moved to another level is a change that is made here on purpose.
	/// </summary>
	[Fact]
	public void Messages_AreExactlyThePinnedSeven_WithTheirIdsAndLevels()
	{
		// Act
		(string Type, string Method, int Id, LogLevel Level)[] actual = [.. Messages().Select(static message => (message.Type, message.Method, message.EventId, message.Level))];

		// Assert
		Assert.Equal(_pinned, actual);
	}

	/// <summary>
	/// Verifies that the ids are the seven of the block, one after the other from the first id, and that each constant of the block is a literal that the pin names: the connect retry first, then the token bucket, the circuit breaker and the lockout guard.
	/// </summary>
	[Fact]
	public void Ids_AreTheFirstSevenOfTheBlock_OneAfterTheOther_AndTheConstantsAreTheLiterals()
	{
		// Act
		int[] ids = [.. Messages().Select(static message => message.EventId)];
		(string Name, int Value)[] constants =
		[
			.. typeof(ResilienceLogBlock).GetFields(BindingFlags.NonPublic | BindingFlags.Static)
				.Where(static field => field.IsLiteral && field.FieldType == typeof(int))
				.Select(static field => (field.Name, (int)field.GetRawConstantValue()!))
				.OrderBy(static pair => pair.Item2),
		];

		// Assert
		Assert.Equal([14000, 14001, 14002, 14003, 14004, 14005, 14006], ids);
		Assert.Equal(
			[("FIRST", 14000), ("CONNECT_RETRYING", 14000), ("TOKEN_BUCKET_SATURATED", 14001), ("CIRCUIT_OPENED", 14002), ("CIRCUIT_CLOSED", 14003), ("CIRCUIT_UNTRACKED", 14004), ("LOCKOUT_LOCKED", 14005), ("LOCKOUT_UNTRACKED", 14006), ("LAST", 14099)],
			constants.OrderBy(static pair => pair.Value).ThenBy(static pair => pair.Name == "FIRST" ? 0 : 1).ToArray());
	}

	/// <summary>
	/// Verifies that every id constant of the block except the two ends is used by exactly one message, so no id is declared twice and no constant is left without a message.
	/// </summary>
	[Fact]
	public void EveryIdConstant_IsUsedByExactlyOneMessage()
	{
		// Arrange
		List<LogMessage> messages = Messages();
		int[] constants = [.. typeof(ResilienceLogBlock).GetFields(BindingFlags.NonPublic | BindingFlags.Static)
			.Where(static field => field.IsLiteral && field.FieldType == typeof(int) && field.Name is not ("FIRST" or "LAST"))
			.Select(static field => (int)field.GetRawConstantValue()!)];

		// Act and Assert
		Assert.Equal(7, constants.Length);
		Assert.All(constants, id => Assert.Single(messages, message => message.EventId == id));
	}

	/// <summary>
	/// Verifies that the block is free and stays free of everything else: the public check accepts it under the owner of the package, a block of another package that shares one id with it is refused once it is reserved, and no id of a message is in a block of NetTiller.Core.
	/// </summary>
	[Fact]
	public void TheBlock_IsReserved_SoNoOtherBlockMayShareAnIdWithIt_AndNoCoreBlockHoldsAnId()
	{
		// Arrange
		IReadOnlyList<string> own = LogEventBlocks.Check(ResilienceLogBlock.OWNER, ResilienceLogBlock.Block);

		// Act
		IReadOnlyList<string> sharedFirst = LogEventBlocks.Check("Other.Package.First", new LogEventRange("Other", 13950, 14000));
		IReadOnlyList<string> sharedLast = LogEventBlocks.Check("Other.Package.Last", new LogEventRange("Other", 14099, 14200));
		IReadOnlyList<string> sharedMiddle = LogEventBlocks.Check("Other.Package.Middle", new LogEventRange("Other", 14003, 14004));
		IReadOnlyList<string> adjacent = LogEventBlocks.Check("Other.Package.Adjacent", new LogEventRange("Other", 14100, 14199));
		int[] ids = [.. Messages().Select(static message => message.EventId)];

		// Assert
		Assert.Empty(own);
		Assert.Single(sharedFirst);
		Assert.Single(sharedLast);
		Assert.Single(sharedMiddle);
		Assert.Empty(adjacent);
		Assert.All(ids, id => Assert.DoesNotContain(LogEventBlocks.Core, core => id >= core.First && id <= core.Last));
	}

	/// <summary>
	/// Verifies that every template is fixed text with simple, PascalCase placeholders, that each placeholder names a parameter, and that every parameter is used.
	/// </summary>
	[Fact]
	public void Templates_AreFixedText_WithPlaceholdersThatMatchTheParameters()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.NotEmpty(messages);
		foreach (LogMessage message in messages)
		{
			Assert.False(string.IsNullOrWhiteSpace(message.Message), $"{message.Name} has no template.");
			Assert.True(message.Message.Length <= 600, $"{message.Name}: the template is {message.Message.Length} characters.");
			Assert.DoesNotContain('\n', message.Message);
			Assert.DoesNotContain('\r', message.Message);
			Assert.DoesNotContain("{{", message.Message, StringComparison.Ordinal);

			List<string> placeholders = [.. _placeholder.Matches(message.Message).Select(static match => match.Groups[1].Value)];
			Assert.All(placeholders, name => Assert.True(_pascalCase.IsMatch(name), $"{message.Name}: the placeholder '{{{name}}}' is not a plain PascalCase name."));

			HashSet<string> parameterNames = new(message.TemplateParameters.Select(static parameter => parameter.Name!), StringComparer.OrdinalIgnoreCase);
			Assert.All(placeholders, name => Assert.True(parameterNames.Contains(name), $"{message.Name}: the placeholder '{{{name}}}' has no parameter."));
			HashSet<string> used = new(placeholders, StringComparer.OrdinalIgnoreCase);
			Assert.All(parameterNames, name => Assert.True(used.Contains(name), $"{message.Name}: the parameter '{name}' is not used by the template."));
			Assert.Equal(placeholders.Count, placeholders.Distinct(StringComparer.Ordinal).Count());
		}
	}

	/// <summary>
	/// Verifies the shape of every message method: static, <see langword="void"/>, not public, with the logger as the first and only logger parameter, and the id and the name set.
	/// </summary>
	[Fact]
	public void Methods_AreNonPublicStaticVoid_WithTheLoggerFirst_AndAnIdAndAName()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.All(messages, message =>
		{
			Assert.True(message.Info.IsStatic, $"{message.Name} is not static.");
			Assert.Equal(typeof(void), message.Info.ReturnType);
			Assert.False(message.Info.IsPublic, $"{message.Name} is public.");
			Assert.True(message.Parameters.Length > 0 && message.Parameters[0].ParameterType == typeof(ILogger), $"{message.Name}: the first parameter is not the logger.");
			Assert.Equal(1, message.Parameters.Count(static parameter => parameter.ParameterType == typeof(ILogger)));
			Assert.False(string.IsNullOrWhiteSpace(message.EventName), $"{message.Name} has no event name.");
			Assert.Matches(@"^[A-Z][A-Za-z0-9]*$", message.EventName!);
		});
		Assert.Equal(messages.Count, messages.Select(static message => message.EventName).Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies that no message takes an exception: the text of a failure, which can hold a host or a command, cannot reach a logger through a message of the package.
	/// </summary>
	[Fact]
	public void NoMessage_TakesAnException()
	{
		// Act and Assert
		Assert.All(Messages(), message => Assert.DoesNotContain(message.Parameters, static parameter => typeof(Exception).IsAssignableFrom(parameter.ParameterType)));
	}

	/// <summary>
	/// Verifies that at Information or above no parameter is named like a secret, a command, device text, a host, a user or the text of a failure, and that the parameters of the guards are numbers: a guard says how many and how long, never which.
	/// </summary>
	[Fact]
	public void AtInformationOrAbove_ParametersAreNumbers_AndNeverNamedLikeDeviceTextOrSecrets()
	{
		// Arrange
		List<LogMessage> messages = [.. Messages().Where(static message => message.Level >= LogLevel.Information)];

		// Act and Assert
		Assert.Equal(6, messages.Count);
		foreach (LogMessage message in messages)
		{
			foreach (ParameterInfo parameter in message.TemplateParameters)
			{
				Assert.False(_forbiddenAtInformation.IsMatch(parameter.Name!), $"{message.Name} ({message.Level}): the parameter '{parameter.Name}' is named like text a device or a secret could supply.");
				Assert.True(parameter.ParameterType == typeof(int) || parameter.ParameterType == typeof(double), $"{message.Name} ({message.Level}): the parameter '{parameter.Name}' is a {parameter.ParameterType.Name}, not a number.");
			}
		}
	}

	/// <summary>
	/// Verifies that at no level does a parameter carry a name that suggests a secret.
	/// </summary>
	[Fact]
	public void AtAnyLevel_NoParameterIsNamedLikeASecret()
	{
		// Act and Assert
		Assert.All(Messages(), message => Assert.All(message.TemplateParameters, parameter =>
			Assert.False(_secretLike.IsMatch(parameter.Name!), $"{message.Name}: the parameter '{parameter.Name}' is named like a secret.")));
	}

	/// <summary>
	/// Verifies, as a control of the rules above, that the patterns find what they are meant to find: a parameter named for a host, a key or a reason is refused at Information, and a plain count is not.
	/// </summary>
	[Fact]
	public void TheRules_FindTheNamesTheyAreMeantToRefuse()
	{
		// Act and Assert
		Assert.All(_refusedNames, name => Assert.Matches(_forbiddenAtInformation, name));
		Assert.All(_acceptedNames, name => Assert.DoesNotMatch(_forbiddenAtInformation, name));
		Assert.Matches(_secretLike, "passwordHash");
		Assert.DoesNotMatch(_secretLike, "capacity");
	}
}
