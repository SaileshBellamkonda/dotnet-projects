// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of the log messages of the Fortinet package as a whole: which messages exist, with which ids and levels, that every template is fixed text, that no message takes an exception, that no parameter is named like device text or a secret, and that the block is
/// free and holds every id. They judge every <c>[LoggerMessage]</c> method of the assembly, so a message that is added later and breaks a rule fails here. They repeat for the package the rules that the hygiene tests of NetTiller.Core hold for the library.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FortinetLogHygieneTests
{
	private const BindingFlags LOG_METHOD_FLAGS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

	/// <summary>The messages as they are pinned, in the order of the id: the type that writes it, the method, the id and the level. A message is added here, never edited in place.</summary>
	private static readonly (string Type, string Method, int Id, LogLevel Level)[] _pinned =
	[
		("FortinetDriver", "LogIgnoredFailure", 14100, LogLevel.Debug),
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
		.. typeof(FortinetLogBlock).Assembly.GetTypes()
			.SelectMany(static type => type.GetMethods(LOG_METHOD_FLAGS))
			.Select(static method => (Method: method, Attribute: method.GetCustomAttribute<LoggerMessageAttribute>()))
			.Where(static pair => pair.Attribute is not null)
			.Select(static pair => new LogMessage(pair.Method.DeclaringType!.Name, pair.Method.Name, pair.Attribute!.EventId, pair.Attribute.EventName, pair.Attribute.Level, pair.Attribute.Message, pair.Method.GetParameters(), pair.Method))
			.OrderBy(static message => message.EventId),
	];

	/// <summary>
	/// Verifies that the scan sees exactly the one message of the package, with the pinned writer, method, id and level, so a message that is added, removed, renamed or moved to another level is a change that is made here on purpose.
	/// </summary>
	[Fact]
	public void Messages_AreExactlyThePinnedOne_WithItsIdAndLevel()
	{
		// Act
		(string Type, string Method, int Id, LogLevel Level)[] actual = [.. Messages().Select(static message => (message.Type, message.Method, message.EventId, message.Level))];

		// Assert
		Assert.Equal(_pinned, actual);
	}

	/// <summary>
	/// Verifies that the id is the first of the block, and that each id constant of the block is a literal that the pin names: the constant of the message and the two ends of the block.
	/// </summary>
	[Fact]
	public void Id_IsTheFirstOfTheBlock_AndTheConstantsAreTheLiterals()
	{
		// Act
		int[] ids = [.. Messages().Select(static message => message.EventId)];
		(string Name, int Value)[] constants =
		[
			.. typeof(FortinetLogBlock).GetFields(BindingFlags.NonPublic | BindingFlags.Static)
				.Where(static field => field.IsLiteral && field.FieldType == typeof(int))
				.Select(static field => (field.Name, (int)field.GetRawConstantValue()!))
				.OrderBy(static pair => pair.Name, StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal([14100], ids);
		Assert.Equal([("FIRST", 14100), ("IGNORED_FAILURE", 14100), ("LAST", 14199)], constants);
	}

	/// <summary>
	/// Verifies that every id constant of the block except the two ends is used by exactly one message, so no id is declared twice and no constant is left without a message.
	/// </summary>
	[Fact]
	public void EveryIdConstant_IsUsedByExactlyOneMessage()
	{
		// Arrange
		List<LogMessage> messages = Messages();
		int[] constants = [.. typeof(FortinetLogBlock).GetFields(BindingFlags.NonPublic | BindingFlags.Static)
			.Where(static field => field.IsLiteral && field.FieldType == typeof(int) && field.Name is not ("FIRST" or "LAST"))
			.Select(static field => (int)field.GetRawConstantValue()!)];

		// Act and Assert
		Assert.Single(constants);
		Assert.All(constants, id => Assert.Single(messages, message => message.EventId == id));
	}

	/// <summary>
	/// Verifies that the block is free and stays free of everything else: the public check accepts it under the owner of the package, a block of another package that shares one id with it is refused (and, being refused, reserves nothing), and no id of a message
	/// is in a block of NetTiller.Core. The two neighbouring ranges are pinned as free of the blocks of NetTiller.Core only: the check of the registry reserves every block it accepts for the rest of the process, so a probe of a free neighbour would hold it under a made-up owner.
	/// </summary>
	[Fact]
	public void TheBlock_IsReserved_SoNoOtherBlockMayShareAnIdWithIt_AndNoCoreBlockHoldsAnId()
	{
		// Arrange
		IReadOnlyList<string> own = LogEventBlocks.Check(FortinetLogBlock.OWNER, FortinetLogBlock.Block);

		// Act
		IReadOnlyList<string> sharedFirst = LogEventBlocks.Check("Other.Package.First", new LogEventRange("Other", 14050, 14100));
		IReadOnlyList<string> sharedLast = LogEventBlocks.Check("Other.Package.Last", new LogEventRange("Other", 14199, 14250));
		IReadOnlyList<string> sharedMiddle = LogEventBlocks.Check("Other.Package.Middle", new LogEventRange("Other", 14150, 14160));
		IReadOnlyList<string> inside = LogEventBlocks.Check("Other.Package.Inside", new LogEventRange("Other", 14100, 14199));
		int[] ids = [.. Messages().Select(static message => message.EventId)];

		// Assert
		Assert.Empty(own);
		Assert.Single(sharedFirst);
		Assert.Single(sharedLast);
		Assert.Single(sharedMiddle);
		Assert.Single(inside);
		Assert.DoesNotContain(LogEventBlocks.Core, static core => core.First <= 14099 && 14000 <= core.Last);
		Assert.DoesNotContain(LogEventBlocks.Core, static core => core.First <= 14299 && 14200 <= core.Last);
		Assert.All(ids, id => Assert.DoesNotContain(LogEventBlocks.Core, core => id >= core.First && id <= core.Last));
	}

	/// <summary>
	/// Verifies that the template of the message is the fixed text that is pinned, with simple, PascalCase placeholders, that each placeholder names a parameter, and that every parameter is used.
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

		Assert.Equal("A best-effort operation failed and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.", Assert.Single(messages).Message);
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
	/// Verifies that no message takes an exception: the text of a failure, which can hold a host or a command, cannot reach a logger through a message of the package, and the one parameter that names the failure is the name of its type.
	/// </summary>
	[Fact]
	public void NoMessage_TakesAnException_AndTheParametersAreExactlyThePinnedNames()
	{
		// Act
		List<LogMessage> messages = Messages();

		// Assert
		Assert.All(messages, static message => Assert.DoesNotContain(message.Parameters, static parameter => typeof(Exception).IsAssignableFrom(parameter.ParameterType)));
		string[] names = [.. Assert.Single(messages).TemplateParameters.Select(static parameter => parameter.Name!)];
		Assert.Equal(["deviceType", "exceptionType"], names);
		Assert.All(Assert.Single(messages).TemplateParameters, static parameter => Assert.Equal(typeof(string), parameter.ParameterType));
	}

	/// <summary>
	/// Verifies that every message of the package is written below the Information level, at Debug, so the rule that refuses names that suggest text from a device or a secret at Information or above has nothing to judge here, and that the control of the rules
	/// below still finds what it refuses.
	/// </summary>
	[Fact]
	public void EveryMessage_IsWrittenBelowTheInformationLevel()
	{
		// Act
		List<LogMessage> aboveDebug = [.. Messages().Where(static message => message.Level >= LogLevel.Information)];

		// Assert
		Assert.Empty(aboveDebug);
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
