// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// Tests the generated messages through Serilog, which renders from the <c>{OriginalFormat}</c> template and the structured
/// properties and ignores the message the formatter produced; the LogMgmt sink works this way.
/// </summary>
[Collection(LogCultureCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SerilogRenderingTests
{
	private static readonly DateTime _date = new(2026, 10, 29, 8, 30, 0, DateTimeKind.Unspecified);

	private static string Render(string uiCulture, string renderCulture)
	{
		CollectingSink sink = new();

		using global::Serilog.Core.Logger serilog = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();
		using SerilogLoggerProvider provider = new(serilog);
		ILogger logger = provider.CreateLogger("tests");

		using (CultureScope scope = new(culture: renderCulture, uiCulture: uiCulture))
		{
			BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);
		}

		return sink.Events.Single().RenderMessage(CultureInfo.GetCultureInfo(renderCulture));
	}

	/// <summary>
	/// Serilog shows the German message, not the neutral one, and formats the values with the culture it is given.
	/// </summary>
	[Fact]
	public void OrderPlaced_InGerman_RendersTheGermanTemplate()
	{
		// Act
		string rendered = Render("de-DE", "de-DE");

		// Assert
		Assert.Equal(string.Create(CultureInfo.GetCultureInfo("de-DE"), $"Bestellung 7 kostet {1234.5m:N2} am {_date:d}."), rendered);
	}

	/// <summary>
	/// A translation that spelled a placeholder in another casing (<c>{orderid}</c>) still renders, because the recorded template uses the property name.
	/// </summary>
	[Fact]
	public void OrderPlaced_WithADifferentlyCasedPlaceholder_DoesNotLeaveAnUnresolvedHole()
	{
		// Act
		string rendered = Render("de-DE", "de-DE");

		// Assert
		Assert.DoesNotContain("{", rendered, StringComparison.Ordinal);
		Assert.Contains("Bestellung 7", rendered, StringComparison.Ordinal);
	}

	/// <summary>
	/// The template follows the culture captured at the call; the values follow the culture Serilog renders with.
	/// </summary>
	[Fact]
	public void OrderPlaced_RenderedWithAnotherCulture_KeepsTheTemplateAndChangesTheValueFormat()
	{
		// Act
		string rendered = Render("de-DE", "fr-FR");

		// Assert
		Assert.Equal(string.Create(CultureInfo.GetCultureInfo("fr-FR"), $"Bestellung 7 kostet {1234.5m:N2} am {_date:d}."), rendered);
	}

	/// <summary>
	/// The neutral message renders through Serilog too.
	/// </summary>
	[Fact]
	public void OrderPlaced_InJapanese_RendersTheNeutralTemplate()
	{
		// Act
		string rendered = Render("ja-JP", "en-US");

		// Assert
		Assert.Equal(string.Create(CultureInfo.GetCultureInfo("en-US"), $"Order 7 costs {1234.5m:N2} on {_date:d}."), rendered);
	}

	private sealed class CollectingSink : ILogEventSink
	{
		public List<LogEvent> Events { get; } = [];

		public void Emit(LogEvent logEvent) => Events.Add(logEvent);
	}
}
