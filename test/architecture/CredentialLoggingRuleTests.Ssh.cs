// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The controls of the SSH part of the credential-logging rule.
/// </summary>
public partial class CredentialLoggingRuleTests
{
	private const string SSH_SAMPLE_PATH = "src/ssh/Sample/SampleLog.cs";

	/// <summary>
	/// Verifies that no SSH library can put a secret, an unredacted name or the message of an exception into a log or a span.
	/// </summary>
	[Fact]
	public void SshLibraries_ShouldLogNoSecretAndNoUnredactedName()
	{
		// Arrange
		List<CSharpSourceFile> files = LoadScannedFiles(ProjectReferenceGraph.Instance.RepositoryRoot);

		// Act
		IReadOnlyList<SourceViolation> violations = CredentialLoggingRules.ScanSsh(files);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("SSH logs and spans that can hold a secret", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the scan sees the log methods it exists for, so that a moved folder cannot make the rule pass on nothing.
	/// </summary>
	[Fact]
	public void SshScan_ShouldSeeTheLogMethodsOfTheLibraries()
	{
		// Arrange
		List<CSharpSourceFile> files = LoadScannedFiles(ProjectReferenceGraph.Instance.RepositoryRoot);

		// Act
		List<string> declaring =
		[
			.. files
				.Where(static file => BannedApiRules.IsScanned(file.RelativePath, CredentialLoggingRules.SshScannedPaths))
				.SelectMany(static file => CredentialLoggingRules.SshLogMethods(file).Select(_ => file.RelativePath)),
		];

		// Assert
		Assert.Contains("src/ssh/Server/Hosting/SshServerLog.cs", declaring);
		Assert.Contains("src/ssh/Client/Connection/SshClientLog.cs", declaring);
		Assert.Contains("src/ssh/Protocol/Transport/SshTransportLog.cs", declaring);
		Assert.Contains("src/ssh/Sftp/Server/SshSftpServerLog.cs", declaring);
		Assert.True(declaring.Count >= 60, $"The scan found only {declaring.Count} log methods.");
	}

	/// <summary>
	/// Control: a log method that takes a secret, raw data, an exception or a name that is not classified is reported.
	/// </summary>
	/// <param name="parameter">The parameter of the sample.</param>
	[Theory]
	[InlineData("string password")]
	[InlineData("string? passphrase")]
	[InlineData("string promptAnswer")]
	[InlineData("string privateKey")]
	[InlineData("string channelData")]
	[InlineData("string command")]
	[InlineData("string accessToken")]
	[InlineData("byte[] blob")]
	[InlineData("ReadOnlyMemory<byte> packet")]
	[InlineData("ReadOnlySpan<char> text")]
	[InlineData("Exception exception")]
	[InlineData("IOException? failure")]
	[InlineData("string user")]
	[InlineData("string userName")]
	[InlineData("string? username")]
	[InlineData("string loginAccount")]
	[InlineData("[IdentifierData] string password")]
	public void SshRule_ShouldReportAParameterThatCanHoldASecretOrAName(string parameter)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(SSH_SAMPLE_PATH, $"namespace GoldBull.Sample;\r\n\r\ninternal static partial class SampleLog\r\n{{\r\n\t[LocalizedLoggerMessage(1, LogLevel.Debug, \"Text.\")]\r\n\tpublic static partial void Said(ILogger? logger, {parameter});\r\n}}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = CredentialLoggingRules.ScanSsh([file]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(SSH_SAMPLE_PATH, violation.File);
		Assert.Equal(6, violation.Line);
		Assert.Equal(CredentialLoggingRules.RULE, violation.Rule);
	}

	/// <summary>
	/// Control: what the libraries log today is no finding, a classified name among it.
	/// </summary>
	/// <param name="parameter">The parameter of the sample.</param>
	[Theory]
	[InlineData("IRedactorProvider redactors, [IdentifierData] string user")]
	[InlineData("[EmailAddressData] string? email")]
	[InlineData("string errorType, string connectionId, string methods")]
	[InlineData("string keyExchange, string hostKey, string clientCipher")]
	[InlineData("string? endPoint, SshDisconnectReason reason, int code, string description")]
	public void SshRule_ShouldAcceptAParameterThatHoldsNoSecret(string parameter)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(SSH_SAMPLE_PATH, $"namespace GoldBull.Sample;\r\n\r\ninternal static partial class SampleLog\r\n{{\r\n\t[LoggerMessage(1, LogLevel.Debug, \"Text.\")]\r\n\tpublic static partial void Said(ILogger? logger, {parameter});\r\n}}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = CredentialLoggingRules.ScanSsh([file]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a write outside a generated method, and the message of an exception in a log call or a span, are reported.
	/// </summary>
	/// <param name="statement">The statement of the sample.</param>
	[Theory]
	[InlineData("logger.LogDebug($\"Sent {password}.\");")]
	[InlineData("logger.LogException(\"Failed.\", exception);")]
	[InlineData("logger?.LogWarning(exception, \"Failed.\");")]
	[InlineData("logger.Log(LogLevel.Debug, \"Failed.\");")]
	[InlineData("using IDisposable? scope = logger.BeginScope(name);")]
	[InlineData("Action<ILogger, string, Exception?> write = LoggerMessage.Define<string>(LogLevel.Debug, default, \"{Text}\");")]
	[InlineData("SampleLog.Failed(logger, exception.Message);")]
	[InlineData("SampleLog.Failed(logger, failure.ToString());")]
	[InlineData("SampleLog.Failed(logger, failure.InnerException?.GetType().Name ?? cause.StackTrace);")]
	[InlineData("span?.SetTag(\"error.type\", exception.Message);")]
	[InlineData("span.SetStatus(ActivityStatusCode.Error, reason);")]
	[InlineData("span?.AddException(exception);")]
	public void SshRule_ShouldReportAWriteThatCanHoldASecret(string statement)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(SSH_SAMPLE_PATH, $"namespace GoldBull.Sample;\r\n\r\ninternal static class Sample\r\n{{\r\n\tpublic static void Write()\r\n\t{{\r\n\t\t{statement}\r\n\t}}\r\n}}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = CredentialLoggingRules.ScanSsh([file]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(7, violation.Line);
		Assert.Equal(CredentialLoggingRules.RULE, violation.Rule);
	}

	/// <summary>
	/// Control: the type of a failure, a generated log call and code outside the SSH libraries are no findings.
	/// </summary>
	[Fact]
	public void SshRule_ShouldAcceptTheTypeOfAFailure_AndIgnoreOtherProducts()
	{
		// Arrange
		const string NAMED = """
			namespace X;

			internal static class S
			{
				private static void A()
				{
					SampleLog.Failed(logger, exception.GetType().Name);
					span?.SetTag("error.type", failure.GetType().FullName).SetStatus(ActivityStatusCode.Error);
					throw new SshException(exception.Message);
				}
			}
			""";
		const string ELSEWHERE = "namespace X;\r\ninternal static class S { static void A() { logger.LogDebug(password); } }\r\n";

		// Act
		IReadOnlyList<SourceViolation> violations = CredentialLoggingRules.ScanSsh(
		[
			CSharpSourceFile.Parse(SSH_SAMPLE_PATH, NAMED),
			CSharpSourceFile.Parse("src/foundation/Elsewhere.cs", ELSEWHERE),
		]);

		// Assert
		Assert.Empty(violations);
	}
}
