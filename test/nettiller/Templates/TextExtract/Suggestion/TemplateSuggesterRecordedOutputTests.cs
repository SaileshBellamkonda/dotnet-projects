// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Parsing;

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Tests of the suggestions for recorded device outputs: each suggested template reads without warning, passes the linter, extracts the output in strict mode and yields the records that the output holds.
/// The expected names, types and cells are written out, not computed from the sample.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateSuggesterRecordedOutputTests
{
	/// <summary>A table whose header words equal its cell count is suggested with typed columns, and the text pins the format of the suggestion.</summary>
	[Fact]
	public void Suggest_OspfNeighborTable_SuggestsTypedColumnsAndExtractsEveryRow()
	{
		// Arrange
		string sample = SuggestionSamples.Read(SuggestionSamples.OSPF_NEIGHBOR);
		string[] expectedLines =
		[
			"textextract 2",
			"",
			"# Suggested from a sample: one record per table row; columns: 6.",
			@"field ADDRESS   `\S+` as ipv4",
			@"field INTERFACE `\S+`",
			@"field STATE     `\S+`",
			@"field ID        `\S+` as ipv4",
			@"field PRI       `\S+` as int",
			@"field DEAD      `\S+` as int",
			"",
			"state Start",
			@"  match `\s*Address\s+Interface\s+State\s+ID\s+Pri\s+Dead\s*$` then goto Table",
			"",
			"state Table",
			@"  match `\s*Address\s+Interface\s+State\s+ID\s+Pri\s+Dead\s*$`",
			@"  match `\s*{{ADDRESS}}\s+{{INTERFACE}}\s+{{STATE}}\s+{{ID}}\s+{{PRI}}\s+{{DEAD}}\s*$` then emit",
			"",
		];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.Equal(string.Join('\n', expectedLines), suggestion.Source);
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Empty(TemplateLinter.Lint(template, TestContext.Current.CancellationToken));
		Assert.Equal(2, template.FormatVersion);
		Assert.Equal(["ADDRESS", "INTERFACE", "STATE", "ID", "PRI", "DEAD"], template.FieldNames);
		Assert.Equal([FieldType.IPv4, FieldType.Text, FieldType.Text, FieldType.IPv4, FieldType.Int, FieldType.Int], SuggestionAssertions.TypesOf(template));

		ExtractResult result = template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal("10.1.2.2", result.Records[0]["ADDRESS"].Text);
		Assert.Equal("ge-0/0/2.0", result.Records[0]["INTERFACE"].Text);
		Assert.Equal("Full", result.Records[0]["STATE"].Text);
		Assert.Equal("2.2.2.2", result.Records[0]["ID"].Canonical);
		Assert.True(result.Records[0]["PRI"].TryGetInt64(out long priority));
		Assert.Equal(1, priority);
		Assert.True(result.Records[0]["DEAD"].TryGetInt64(out long dead));
		Assert.Equal(37, dead);
		Assert.Equal("10.1.3.3", result.Records[1]["ADDRESS"].Text);
		Assert.Equal("ge-0/0/3.0", result.Records[1]["INTERFACE"].Text);
	}

	/// <summary>A table with a separator line, names of two words and rows that start with a space is suggested with a header rule, a separator rule and the names of the columns.</summary>
	[Fact]
	public void Suggest_ModuleTable_NamesColumnsFromTheHeaderAndSkipsTheSeparator()
	{
		// Arrange
		string sample = SuggestionSamples.Read(SuggestionSamples.MODULE);

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Empty(TemplateLinter.Lint(template, TestContext.Current.CancellationToken));
		Assert.Equal(["SWITCH", "PORTS", "MODEL", "SERIAL_NO", "MAC_ADDRESS", "HW_VER", "SW_VER"], template.FieldNames);
		Assert.Equal([FieldType.Int, FieldType.Int, FieldType.Text, FieldType.Text, FieldType.Mac, FieldType.Text, FieldType.Text], SuggestionAssertions.TypesOf(template));
		Assert.Contains(@"  match `\s*Switch\s+Ports\s+Model\s+Serial\s+No\.\s+MAC\s+address\s+Hw\s+Ver\.\s+Sw\s+Ver\.\s*$`" + "\n", suggestion.Source, StringComparison.Ordinal);
		Assert.Contains(@"  match `\s*[\-][\-\s]*$`" + "\n", suggestion.Source, StringComparison.Ordinal);

		ExtractResult result = template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal("1", result.Records[0]["SWITCH"].Text);
		Assert.True(result.Records[0]["PORTS"].TryGetInt64(out long ports));
		Assert.Equal(28, ports);
		Assert.Equal("C9200L-24T-4G-E", result.Records[0]["MODEL"].Text);
		Assert.Equal("3YEEQEY2MND", result.Records[0]["SERIAL_NO"].Text);
		Assert.Equal("dc:8c:53:22:19:c6", result.Records[0]["MAC_ADDRESS"].Canonical);
		Assert.Equal("16.12.6", result.Records[1]["SW_VER"].Text);
		Assert.Equal("CBC7DQFNB7F", result.Records[1]["SERIAL_NO"].Text);
	}

	/// <summary>A table among free text lines, with ten columns of which two hold numbers or words, is suggested with the columns that every value supports.</summary>
	[Fact]
	public void Suggest_BgpSummary_TypesOnlyTheColumnsWhoseEveryValueIsValid()
	{
		// Arrange
		string sample = SuggestionSamples.Read(SuggestionSamples.BGP_SUMMARY);

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 3);
		Assert.Equal(["NEIGHBOR", "V", "AS", "MSGRCVD", "MSGSENT", "TBLVER", "INQ", "OUTQ", "UP_DOWN", "STATE_PFXRCD"], template.FieldNames);
		Assert.Equal(
			[FieldType.IPv4, FieldType.Int, FieldType.Int, FieldType.Int, FieldType.Int, FieldType.Int, FieldType.Int, FieldType.Int, FieldType.Text, FieldType.Text],
			SuggestionAssertions.TypesOf(template));

		ExtractResult result = template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal("123.123.123.123", result.Records[1]["NEIGHBOR"].Text);
		Assert.True(result.Records[1]["AS"].TryGetInt64(out long system));
		Assert.Equal(345612, system);
		Assert.Equal("never", result.Records[2]["UP_DOWN"].Text);
		Assert.Equal("Active", result.Records[2]["STATE_PFXRCD"].Text);
	}

	/// <summary>The key and value lines of a version output among free text become one record with a field for each key, and the keys of an empty value are kept.</summary>
	[Fact]
	public void Suggest_VersionWithKeyAndValueLines_SuggestsOneRecordWithAFieldForEachKey()
	{
		// Arrange
		string sample = SuggestionSamples.Read(SuggestionSamples.XR_VERSION);

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Empty(TemplateLinter.Lint(template, TestContext.Current.CancellationToken));
		Assert.Equal(["BUILD_INFORMATION", "BUILT_BY", "BUILT_ON", "BUILT_HOST", "WORKSPACE", "VERSION", "LOCATION"], template.FieldNames);
		Assert.All(SuggestionAssertions.TypesOf(template), static type => Assert.Equal(FieldType.Text, type));

		ExtractRecord record = template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records[0];
		Assert.Equal(string.Empty, record["BUILD_INFORMATION"].Text);
		Assert.Equal("ahoang", record["BUILT_BY"].Text);
		Assert.Equal("Wed Aug  8 17:29:38 PDT 2018", record["BUILT_ON"].Text);
		Assert.Equal("iox-ucs-019", record["BUILT_HOST"].Text);
		Assert.Equal("6.5.1", record["VERSION"].Text);
		Assert.Equal("/opt/cisco/XR/packages/", record["LOCATION"].Text);
	}

	/// <summary>Key and value lines with aligned keys and an empty value give a record whose empty field is the empty text.</summary>
	[Fact]
	public void Suggest_PortMonitor_KeepsTheKeyOfAnEmptyValue()
	{
		// Arrange
		string sample = SuggestionSamples.Read(SuggestionSamples.PORT_MONITOR);

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal(["NAME", "STATUS", "AUTO_NEGOTIATION", "ADVERTISING", "LINK_PARTNER_ADVERTISING"], template.FieldNames);
		Assert.Contains(@"  match `\s*link-partner-advertising\s*:(?:\s+{{LINK_PARTNER_ADVERTISING}})?\s*$`" + "\n", suggestion.Source, StringComparison.Ordinal);

		ExtractRecord record = template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records[0];
		Assert.Equal("ether30", record["NAME"].Text);
		Assert.Equal("no-link", record["STATUS"].Text);
		Assert.Equal("10M-half,10M-full,100M-half,100M-full,1000M-half,1000M-full", record["ADVERTISING"].Text);
		Assert.Equal(string.Empty, record["LINK_PARTNER_ADVERTISING"].Text);
	}

	/// <summary>The recorded output of a switch version, which has only two key and value lines, is suggested as one record whose address is a typed MAC address.</summary>
	[Fact]
	public void Suggest_SwitchVersionOutput_SuggestsTheTwoKeysAndTypesTheAddress()
	{
		// Arrange
		string sample = BundleSamples.SHOW_VERSION;

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal(["ROM", "BASE_ETHERNET_MAC_ADDRESS"], template.FieldNames);
		Assert.Equal([FieldType.Text, FieldType.Mac], SuggestionAssertions.TypesOf(template));

		ExtractRecord record = template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records[0];
		Assert.Equal("Bootstrap program is C2960X boot loader", record["ROM"].Text);
		Assert.Equal("00:1A:2B:3C:4D:5E", record["BASE_ETHERNET_MAC_ADDRESS"].Text);
		Assert.Equal("00:1a:2b:3c:4d:5e", record["BASE_ETHERNET_MAC_ADDRESS"].Canonical);
	}

	/// <summary>The whole text suggested for the module table is the recorded one: a table that the words take whole is read by words.</summary>
	[Fact]
	public void Suggest_ModuleTable_GivesTheRecordedText()
	{
		// Arrange
		string[] expectedLines =
		[
			"textextract 2",
			"",
			"# Suggested from a sample: one record per table row; columns: 7.",
			@"field SWITCH      `\S+` as int",
			@"field PORTS       `\S+` as int",
			@"field MODEL       `\S+`",
			@"field SERIAL_NO   `\S+`",
			@"field MAC_ADDRESS `\S+` as mac",
			@"field HW_VER      `\S+`",
			@"field SW_VER      `\S+`",
			"",
			"state Start",
			@"  match `\s*Switch\s+Ports\s+Model\s+Serial\s+No\.\s+MAC\s+address\s+Hw\s+Ver\.\s+Sw\s+Ver\.\s*$` then goto Table",
			"",
			"state Table",
			@"  match `\s*Switch\s+Ports\s+Model\s+Serial\s+No\.\s+MAC\s+address\s+Hw\s+Ver\.\s+Sw\s+Ver\.\s*$`",
			@"  match `\s*[\-][\-\s]*$`",
			@"  match `\s*{{SWITCH}}\s+{{PORTS}}\s+{{MODEL}}\s+{{SERIAL_NO}}\s+{{MAC_ADDRESS}}\s+{{HW_VER}}\s+{{SW_VER}}\s*$` then emit",
			"",
		];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(SuggestionSamples.Read(SuggestionSamples.MODULE));

		// Assert
		Assert.Equal(string.Join('\n', expectedLines), suggestion.Source);
	}

	/// <summary>The whole text suggested for the BGP summary, whose numbers are aligned to the right, is the recorded one.</summary>
	[Fact]
	public void Suggest_BgpSummary_GivesTheRecordedText()
	{
		// Arrange
		string[] expectedLines =
		[
			"textextract 2",
			"",
			"# Suggested from a sample: one record per table row; columns: 10.",
			@"field NEIGHBOR     `\S+` as ipv4",
			@"field V            `\S+` as int",
			@"field AS           `\S+` as int",
			@"field MSGRCVD      `\S+` as int",
			@"field MSGSENT      `\S+` as int",
			@"field TBLVER       `\S+` as int",
			@"field INQ          `\S+` as int",
			@"field OUTQ         `\S+` as int",
			@"field UP_DOWN      `\S+`",
			@"field STATE_PFXRCD `\S+`",
			"",
			"state Start",
			@"  match `\s*Neighbor\s+V\s+AS\s+MsgRcvd\s+MsgSent\s+TblVer\s+InQ\s+OutQ\s+Up/Down\s+State/PfxRcd\s*$` then goto Table",
			"",
			"state Table",
			@"  match `\s*Neighbor\s+V\s+AS\s+MsgRcvd\s+MsgSent\s+TblVer\s+InQ\s+OutQ\s+Up/Down\s+State/PfxRcd\s*$`",
			@"  match `\s*{{NEIGHBOR}}\s+{{V}}\s+{{AS}}\s+{{MSGRCVD}}\s+{{MSGSENT}}\s+{{TBLVER}}\s+{{INQ}}\s+{{OUTQ}}\s+{{UP_DOWN}}\s+{{STATE_PFXRCD}}\s*$` then emit",
			"",
		];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(SuggestionSamples.Read(SuggestionSamples.BGP_SUMMARY));

		// Assert
		Assert.Equal(string.Join('\n', expectedLines), suggestion.Source);
	}

	/// <summary>The whole text suggested for the version output of key and value lines among free text is the recorded one.</summary>
	[Fact]
	public void Suggest_XrVersion_GivesTheRecordedText()
	{
		// Arrange
		string[] expectedLines =
		[
			"textextract 2",
			"",
			"# Suggested from a sample: one record per block of key and value lines; keys: 7.",
			@"field BUILD_INFORMATION `.*\S`",
			@"field BUILT_BY          `.*\S`",
			@"field BUILT_ON          `.*\S`",
			@"field BUILT_HOST        `.*\S`",
			@"field WORKSPACE         `.*\S`",
			@"field VERSION           `.*\S`",
			@"field LOCATION          `.*\S`",
			"",
			"state Start",
			@"  match `\s*Build\s+Information\s*:(?:\s+{{BUILD_INFORMATION}})?\s*$`",
			@"  match `\s*Built\s+By\s*:(?:\s+{{BUILT_BY}})?\s*$`",
			@"  match `\s*Built\s+On\s*:(?:\s+{{BUILT_ON}})?\s*$`",
			@"  match `\s*Built\s+Host\s*:(?:\s+{{BUILT_HOST}})?\s*$`",
			@"  match `\s*Workspace\s*:(?:\s+{{WORKSPACE}})?\s*$`",
			@"  match `\s*Version\s*:(?:\s+{{VERSION}})?\s*$`",
			@"  match `\s*Location\s*:(?:\s+{{LOCATION}})?\s*$`",
			"",
		];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(SuggestionSamples.Read(SuggestionSamples.XR_VERSION));

		// Assert
		Assert.Equal(string.Join('\n', expectedLines), suggestion.Source);
	}

	/// <summary>The whole text suggested for the port monitor output is the recorded one.</summary>
	[Fact]
	public void Suggest_PortMonitor_GivesTheRecordedText()
	{
		// Arrange
		string[] expectedLines =
		[
			"textextract 2",
			"",
			"# Suggested from a sample: one record per block of key and value lines; keys: 5.",
			@"field NAME                     `.*\S`",
			@"field STATUS                   `.*\S`",
			@"field AUTO_NEGOTIATION         `.*\S`",
			@"field ADVERTISING              `.*\S`",
			@"field LINK_PARTNER_ADVERTISING `.*\S`",
			"",
			"state Start",
			@"  match `\s*name\s*:(?:\s+{{NAME}})?\s*$`",
			@"  match `\s*status\s*:(?:\s+{{STATUS}})?\s*$`",
			@"  match `\s*auto-negotiation\s*:(?:\s+{{AUTO_NEGOTIATION}})?\s*$`",
			@"  match `\s*advertising\s*:(?:\s+{{ADVERTISING}})?\s*$`",
			@"  match `\s*link-partner-advertising\s*:(?:\s+{{LINK_PARTNER_ADVERTISING}})?\s*$`",
			"",
		];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(SuggestionSamples.Read(SuggestionSamples.PORT_MONITOR));

		// Assert
		Assert.Equal(string.Join('\n', expectedLines), suggestion.Source);
	}

	/// <summary>The whole text suggested for the switch version output is the recorded one.</summary>
	[Fact]
	public void Suggest_SwitchVersionOutput_GivesTheRecordedText()
	{
		// Arrange
		string[] expectedLines =
		[
			"textextract 2",
			"",
			"# Suggested from a sample: one record per block of key and value lines; keys: 2.",
			@"field ROM                       `.*\S`",
			@"field BASE_ETHERNET_MAC_ADDRESS `.*\S` as mac",
			"",
			"state Start",
			@"  match `\s*ROM\s*:(?:\s+{{ROM}})?\s*$`",
			@"  match `\s*Base\s+Ethernet\s+MAC\s+Address\s*:(?:\s+{{BASE_ETHERNET_MAC_ADDRESS}})?\s*$`",
			"",
		];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(BundleSamples.SHOW_VERSION);

		// Assert
		Assert.Equal(string.Join('\n', expectedLines), suggestion.Source);
	}
}
