// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The part of the credential-logging rule for the SSH libraries, whose secrets are passwords, passphrases, prompt
/// answers, keys and the data of a channel.
/// </summary>
/// <remarks>
/// <para>
/// A file under <c>src/ssh/</c> logs only through generated methods, so that what can reach a log is what their parameters
/// say. Such a method takes no parameter that is named after a secret, no raw data and no exception, whose message can
/// hold anything; a parameter that names a person is classified, so that it is redacted before any provider sees it. The
/// message of an exception reaches no log call, span tag, span status or span event either: a failure is named by its type.
/// </para>
/// </remarks>
internal static partial class CredentialLoggingRules
{
	/// <summary>
	/// The folders that the SSH part of the rule scans.
	/// </summary>
	public static readonly ImmutableArray<string> SshScannedPaths = ["src/ssh"];

	private static readonly ImmutableArray<string> _logAttributes = ["LocalizedLoggerMessage", "LoggerMessage"];

	private static readonly FrozenSet<string> _secretWords = FrozenSet.ToFrozenSet(
		["password", "passphrase", "secret", "answer", "answers", "credential", "credentials", "token", "scalar", "seed", "payload", "data", "bytes", "buffer", "command", "content", "input", "output", "prompt", "banner"],
		StringComparer.OrdinalIgnoreCase);

	private static readonly FrozenSet<string> _personWords = FrozenSet.ToFrozenSet(
		["user", "username", "account", "login", "principal", "email"],
		StringComparer.OrdinalIgnoreCase);

	private static readonly FrozenSet<string> _directCalls = FrozenSet.ToFrozenSet(
		["LogTrace", "LogDebug", "LogInformation", "LogWarning", "LogError", "LogCritical", "LogException", "BeginScope", "AddException", "RecordException"],
		StringComparer.Ordinal);

	/// <summary>
	/// Scans the SSH files among the given ones for what could put a secret or an unredacted name into a log or a span.
	/// </summary>
	/// <param name="files">The parsed files.</param>
	/// <returns>One finding per parameter or call that the rule does not allow.</returns>
	public static IReadOnlyList<SourceViolation> ScanSsh(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		List<SourceViolation> violations = [];

		foreach (CSharpSourceFile file in files.Where(static file => BannedApiRules.IsScanned(file.RelativePath, SshScannedPaths)))
		{
			SyntaxNode root = file.Tree.GetRoot();

			foreach (ParameterSyntax parameter in SshLogMethods(file).SelectMany(static method => method.ParameterList.Parameters))
			{
				if (FindingOf(parameter) is string finding)
				{
					violations.Add(new(file.RelativePath, CSharpSourceFile.LineOf(parameter), RULE, finding));
				}
			}

			foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				if (FindingOf(call) is string finding)
				{
					violations.Add(new(file.RelativePath, CSharpSourceFile.LineOf(call), RULE, finding));
				}
			}
		}

		return violations;
	}

	/// <summary>
	/// Gets the generated log methods that a file declares.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <returns>The declarations.</returns>
	public static IEnumerable<MethodDeclarationSyntax> SshLogMethods(CSharpSourceFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		return file.Tree.GetRoot()
			.DescendantNodes()
			.OfType<MethodDeclarationSyntax>()
			.Where(static method => method.AttributeLists
				.SelectMany(static list => list.Attributes)
				.Any(static attribute => _logAttributes.Contains(attribute.Name.ToString())));
	}

	private static string? FindingOf(ParameterSyntax parameter)
	{
		string name = parameter.Identifier.ValueText;
		string type = parameter.Type?.ToString().TrimEnd('?') ?? string.Empty;
		string[] words = [.. Word().Matches(name).Select(static match => match.Value)];

		if (type.EndsWith("Exception", StringComparison.Ordinal))
		{
			return $"the log parameter '{name}' is an exception, whose message can hold anything: log the name of its type";
		}

		if (type is "byte[]" or "char[]" || type.Contains("<byte>", StringComparison.Ordinal) || type.Contains("<char>", StringComparison.Ordinal))
		{
			return $"the log parameter '{name}' is raw data, which can be a secret";
		}

		// Both the words and their pairs are looked at: privateKey is a secret, hostKey the name of an algorithm.
		if (words.Any(_secretWords.Contains) || SecretKey().IsMatch(name))
		{
			return $"the log parameter '{name}' is named after a secret, which is never logged";
		}

		bool person = words.Any(_personWords.Contains) || _personWords.Contains(name);
		bool classified = parameter.AttributeLists
			.SelectMany(static list => list.Attributes)
			.Any(static attribute => attribute.Name.ToString().EndsWith("Data", StringComparison.Ordinal));

		return person && !classified
			? $"the log parameter '{name}' names a person and carries no data classification, so it is not redacted"
			: null;
	}

	private static string? FindingOf(InvocationExpressionSyntax call)
	{
		(string target, string method) = call.Expression switch
		{
			MemberAccessExpressionSyntax access => (access.Expression.ToString(), access.Name.Identifier.ValueText),
			MemberBindingExpressionSyntax binding => (string.Empty, binding.Name.Identifier.ValueText),
			_ => (string.Empty, string.Empty),
		};
		SeparatedSyntaxList<ArgumentSyntax> arguments = call.ArgumentList.Arguments;
		bool logsDirectly = _directCalls.Contains(method)
			|| (method == "Log" && arguments.Count > 0 && arguments[0].ToString().StartsWith("LogLevel.", StringComparison.Ordinal))
			|| (method == "Define" && target.EndsWith("LoggerMessage", StringComparison.Ordinal));

		if (logsDirectly)
		{
			return $"'{method}' writes outside a generated log method, whose parameters are what the rule can read";
		}

		if (method == "SetStatus" && arguments.Count > 1)
		{
			return "a span status carries no description, which tends to be the message of an exception";
		}

		bool reports = method is "SetTag" or "AddTag" || target.EndsWith("Log", StringComparison.Ordinal);

		return reports && arguments.Any(static argument => argument.DescendantNodes().Any(IsExceptionText))
			? $"'{method}' is given the text of an exception, which can hold anything: give the name of its type"
			: null;
	}

	private static bool IsExceptionText(SyntaxNode node) => node switch
	{
		MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Message" or "StackTrace" } => true,
		InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ToString" } access } =>
			ExceptionName().IsMatch(access.Expression.ToString()),
		_ => false,
	};

	/// <summary>
	/// Matches one word of a camel-case name.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"[A-Z]?[a-z]+|[A-Z]+(?![a-z])", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Word();

	/// <summary>
	/// Matches the name of a key that must stay secret.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"(?:private|session|shared|derived)Key|keyMaterial", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 2000)]
	private static partial Regex SecretKey();

	/// <summary>
	/// Matches a variable that holds an exception.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"(?:exception|failure|fault|error|cause)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 2000)]
	private static partial Regex ExceptionName();
}
