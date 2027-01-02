// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.FileProviders;

namespace GoldBull.LogMgmt.Api;

/// <summary>What the default redactor hides from the callers of the log API.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogRedactionTests
{
	private static LogRecord Record(string message = "message", string? exception = "IOException: disk")
	{
		LogRecord record = new()
		{
			Id = Guid.NewGuid(),
			ApplicationId = LogApiHost.FirstApplication,
			Timestamp = LogApiHost.Start,
			Level = "Error",
			Message = message,
			Exception = exception,
			TraceId = "trace",
			SpanId = "span",
		};
		record.Properties["Password"] = "hunter2";
		record.Properties["API_KEY"] = "abc";
		record.Properties["host"] = "web-1";

		return record;
	}

	private static LogRedactor Redactor(params string[] patterns)
	{
		LogRedactionOptions options = new();
		foreach (string pattern in patterns)
		{
			options.Patterns.Add(pattern);
		}

		return new LogRedactor(options);
	}

	[Fact]
	public void Redact_CallerWithoutTheRight_LeavesTheExceptionOutAndMasksTheDefaultKeys()
	{
		LogRecord stored = Record();

		LogRecord shown = Redactor().Redact(stored, canReadSensitive: false);

		Assert.Null(shown.Exception);
		Assert.Equal(("***", "***", "web-1"), (shown.Properties["Password"], shown.Properties["API_KEY"], shown.Properties["host"]));
		Assert.Equal((stored.Id, stored.Timestamp, stored.Level, "message", "trace", "span"), (shown.Id, shown.Timestamp, shown.Level, shown.Message, shown.TraceId, shown.SpanId));

		// The stored entry is as it was.
		Assert.Equal("IOException: disk", stored.Exception);
		Assert.Equal("hunter2", stored.Properties["Password"]);
	}

	[Theory]
	[InlineData("password")]
	[InlineData("PassWord")]
	[InlineData("SECRET")]
	[InlineData("Token")]
	[InlineData("Authorization")]
	[InlineData("ApiKey")]
	[InlineData("api-key")]
	[InlineData("api key")]
	[InlineData("Cookie")]
	public void IsSensitiveProperty_DefaultKeyInAnyCase_IsTrue(string key)
	{
		Assert.True(Redactor().IsSensitiveProperty(key));
		Assert.False(Redactor().IsSensitiveProperty("host"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Redact_Pattern_IsMaskedForEveryCaller(bool sensitive)
	{
		LogRedactor redactor = Redactor("card \\d{4}", "(?i)ssn=\\S+");

		LogRecord shown = redactor.Redact(Record("paid with card 1234 and SSN=42 today", "no card 5678 here"), sensitive);

		Assert.True(redactor.MasksMessages);
		Assert.True(Redactor().MasksMessages);
		Assert.Equal("paid with *** and *** today", shown.Message);
		Assert.Equal(sensitive ? "no *** here" : null, shown.Exception);
	}

	// Each pattern is matched against the stored text, so the mask of one cannot keep another from matching.
	[Fact]
	public void Redact_OverlappingPatterns_MaskTheUnion()
		=> Assert.Equal("a *** b", Redactor("user=\\w+", "user=\\w+ pass=\\w+", "x*").Redact(Record("a user=bob pass=pw b"), canReadSensitive: false).Message);

	[Theory]
	[InlineData(false, false, "***")]
	[InlineData(true, false, "***")]
	[InlineData(false, true, "***")]
	[InlineData(true, true, "hunter2")]
	public void Redact_MaskedKeys_AreShownToSensitiveReadersOnlyWhenConfigured(bool sensitive, bool configured, string expected)
	{
		LogRedactor redactor = new(new LogRedactionOptions { ShowMaskedPropertiesToSensitiveReaders = configured });

		LogRecord shown = redactor.Redact(Record(), sensitive);

		Assert.Equal(expected, shown.Properties["Password"]);
		Assert.Equal(sensitive ? "IOException: disk" : null, shown.Exception);
	}

	[Theory]
	[InlineData(false, false, "login \"***\" with *** and ***", null)]
	[InlineData(true, false, "login \"***\" with *** and ***", "*** was refused")]
	[InlineData(true, true, "login \"hunter2\" with abc and hunter2", "hunter2 was refused")]
	public void Redact_ValueOfAMaskedKey_IsMaskedInMessageAndException(bool sensitive, bool configured, string message, string? exception)
	{
		LogRedactor redactor = new(new LogRedactionOptions { ShowMaskedPropertiesToSensitiveReaders = configured });

		LogRecord shown = redactor.Redact(Record("login \"hunter2\" with abc and hunter2", "hunter2 was refused"), sensitive);

		Assert.Equal((message, exception), (shown.Message, shown.Exception));
	}

	// A rendered message escapes a quote inside a text value, and a value or a message that was cut at ingest ends with
	// an ellipsis: what is left of the secret is masked in each case.
	[Theory]
	[InlineData("pa\"ss", "value \"pa\\\"ss\" end", "value \"***\" end")]
	[InlineData("secretvalu\u2026", "got secretvalue123", "got ***")]
	[InlineData("secretvalue", "got secretva\u2026", "got ***\u2026")]
	[InlineData("", "nothing to hide", "nothing to hide")]
	public void Redact_ValueInAnotherForm_IsMasked(string value, string message, string expected)
	{
		LogRecord stored = Record(message);
		stored.Properties["token"] = value;
		stored.Properties.Remove("Password");
		stored.Properties.Remove("API_KEY");

		Assert.Equal(expected, Redactor().Redact(stored, canReadSensitive: false).Message);
	}

	[Fact]
	public void MasksMessages_NoKeyAndNoPattern_IsFalse()
	{
		LogRedactionOptions options = new();
		options.MaskedPropertyKeys.Clear();

		Assert.False(new LogRedactor(options).MasksMessages);
	}

	[Fact]
	public void Redact_PatternThatTimesOut_MasksTheWholeField()
	{
		LogRedactionOptions options = new() { PatternTimeout = TimeSpan.FromTicks(1) };
		options.Patterns.Add("(a|b|ab)*c\\d");
		string text = new('a', 4 * 1024 * 1024);

		LogRecord shown = new LogRedactor(options).Redact(Record(text, text), canReadSensitive: true);

		Assert.Equal(("***", "***"), (shown.Message, shown.Exception));
	}

	// A backreference and a lookahead need backtracking.
	[Theory]
	[InlineData("(a)\\1")]
	[InlineData("a(?=b)")]
	[InlineData("(unclosed")]
	[InlineData("")]
	public void Start_PatternThatCannotBeNonBacktracking_IsRefused(string pattern)
	{
		LogMgmtApiOptions options = new();
		options.Redaction.Patterns.Add(pattern);

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => new ServiceCollection().AddLogMgmtApi(options, new Environment()));

		Assert.Contains("Patterns:0", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Start_WithoutARedactorOfTheHost_RegistersTheDefaultOne()
	{
		ServiceCollection services = new();
		services.AddLogMgmtApi(new LogMgmtApiOptions(), new Environment());
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.IsType<LogRedactor>(provider.GetRequiredService<ILogRedactor>());
	}

	private sealed class Environment : IHostEnvironment
	{
		public string EnvironmentName { get; set; } = "Production";

		public string ApplicationName { get; set; } = "tests";

		public string ContentRootPath { get; set; } = string.Empty;

		public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
	}
}
