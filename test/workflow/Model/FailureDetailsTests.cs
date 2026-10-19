// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="FailureDetails"/>'s behavior (exception capture, inner-failure chaining, cause inspection)
/// and its wire shape against the golden's <c>failureDetails</c> object (see e.g.
/// <c>test/workflow/Goldens/StepFailedEvent.json</c>: <c>errorType</c>/<c>errorMessage</c>/<c>isNonRetriable</c>,
/// with the null <c>stackTrace</c>/<c>innerFailure</c> omitted). No property here is renamed from the
/// reference (no external contract forces it), so no <c>[JsonPropertyName]</c> pin is
/// needed.
/// </summary>
public sealed class FailureDetailsTests
{
	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void FromException_CapturesTypeAndMessage()
	{
		InvalidOperationException exception = new("test failure");

		FailureDetails details = FailureDetails.FromException(exception);

		Assert.Equal(typeof(InvalidOperationException).FullName, details.ErrorType);
		Assert.Equal("test failure", details.ErrorMessage);
		Assert.False(details.IsNonRetriable);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void FromException_ChainsInnerExceptionsIntoInnerFailure()
	{
		InvalidOperationException outer = new("outer", new ArgumentException("inner"));

		FailureDetails details = FailureDetails.FromException(outer);

		Assert.NotNull(details.InnerFailure);
		Assert.Equal(typeof(ArgumentException).FullName, details.InnerFailure!.ErrorType);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsCausedBy_FindsAMatchAnywhereInTheInnerFailureChain()
	{
		InvalidOperationException outer = new("outer", new ArgumentException("inner"));

		FailureDetails details = FailureDetails.FromException(outer);

		Assert.True(details.IsCausedBy<ArgumentException>());
		Assert.True(details.IsCausedBy<InvalidOperationException>());
		Assert.False(details.IsCausedBy<NotSupportedException>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsCausedBy_DoesNotMatchBaseOrInterfaceTypes_ByDeliberateDesign()
	{
		// Deliberate design (see FailureDetails.IsCausedBy's remarks): this is an exact
		// ErrorType string match, not a base-type/interface assignability check, so a base type like Exception
		// itself never matches even though every concrete exception derives from it.
		FailureDetails details = FailureDetails.FromException(new InvalidOperationException("boom"));

		Assert.True(details.IsCausedBy<InvalidOperationException>());
		Assert.False(details.IsCausedBy<Exception>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_OmitsNullStackTraceAndInnerFailure()
	{
		FailureDetails details = new("System.InvalidOperationException", "test failure", stackTrace: null, innerFailure: null, isNonRetriable: false);

		string json = JsonSerializer.Serialize(details, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal("System.InvalidOperationException", document.RootElement.GetProperty("errorType").GetString());
		Assert.Equal("test failure", document.RootElement.GetProperty("errorMessage").GetString());
		Assert.False(document.RootElement.GetProperty("isNonRetriable").GetBoolean());
		Assert.False(document.RootElement.TryGetProperty("stackTrace", out _));
		Assert.False(document.RootElement.TryGetProperty("innerFailure", out _));
	}

	[Theory]
	[InlineData(typeof(TaskCanceledException), FailureCategory.Canceled)]
	[InlineData(typeof(TimeoutException), FailureCategory.Transient)]
	[InlineData(typeof(ArgumentException), FailureCategory.CallerOrConfig)]
	[InlineData(typeof(InvalidOperationException), FailureCategory.CallerOrConfig)]
	[InlineData(typeof(FormatException), FailureCategory.CallerOrConfig)]
	[InlineData(typeof(KeyNotFoundException), FailureCategory.CallerOrConfig)]
	[InlineData(typeof(NotSupportedException), FailureCategory.Unknown)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void FromException_ClassifiesKnownExceptionTypes(Type exceptionType, FailureCategory expected)
	{
		Exception exception = (Exception)Activator.CreateInstance(exceptionType, "boom")!;

		FailureDetails details = FailureDetails.FromException(exception);

		Assert.Equal(expected, details.Category);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void FromException_ClassifiesEachInnerFailureIndependently()
	{
		// Category is computed once per level, from that level's own exception — never inherited from its
		// wrapper. A timeout wrapped in a generic exception must still classify as Transient at its own level.
		InvalidOperationException outer = new("outer", new TimeoutException("inner"));

		FailureDetails details = FailureDetails.FromException(outer);

		Assert.Equal(FailureCategory.CallerOrConfig, details.Category);
		Assert.Equal(FailureCategory.Transient, details.InnerFailure!.Category);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_DefaultsCategoryToUnknown()
	{
		FailureDetails details = new("Contoso.PaymentDeclined", "card expired");

		Assert.Equal(FailureCategory.Unknown, details.Category);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_OmitsCategoryWhenUnknown()
	{
		// The load-bearing case: every golden and every previously-persisted row was captured before this
		// property existed, so writing it unconditionally would add a field to all of them.
		FailureDetails details = new("System.InvalidOperationException", "test failure");

		string json = JsonSerializer.Serialize(details, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.False(document.RootElement.TryGetProperty("category", out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_IncludesCategoryWhenClassified()
	{
		FailureDetails details = FailureDetails.FromException(new TimeoutException("slow"));

		string json = JsonSerializer.Serialize(details, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal("Transient", document.RootElement.GetProperty("category").GetString());
	}
}
