// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.OpsRotaPlus.Alerts;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertParserTests
{
	[Theory]
	[InlineData(AlertFormat.Alertmanager, "alertmanager-firing", "hook")]
	[InlineData(AlertFormat.Grafana, "grafana-firing", "hook/org/1")]
	[InlineData(AlertFormat.Generic, "generic-event", "hook")]
	public void Parse_PicksTheFormatOfTheSource(AlertFormat format, string fixture, string expected)
	{
		AlertSourceOptions source = new() { Format = format };
		source.Generic.KeyPath = "id";

		Assert.Equal(expected, AlertParser.Parse(Payload.Fixture(fixture), "hook", source).Source);
	}

	[Fact]
	public void Parse_UnknownFormat_IsRefused()
		=> Assert.Throws<AlertParseException>(
			() => AlertParser.Parse(Payload.Fixture("generic-event"), "hook", new AlertSourceOptions { Format = (AlertFormat)99 }));
}
