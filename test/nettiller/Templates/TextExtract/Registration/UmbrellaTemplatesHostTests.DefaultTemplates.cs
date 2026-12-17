// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0001 // The tests call the verbs of the experimental Huawei package.

using GoldBull.NetTiller.Templates.TextExtract.Parsing;
using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.SelectingTemplateEngine;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

public sealed partial class UmbrellaTemplatesHostTests
{
	/// <summary>
	/// Verifies, on the real builder, that the umbrella verb that removes the default templates removes the packs that the umbrella added: nothing is served for the platform of any package afterwards, and nothing is written.
	/// </summary>
	[Fact]
	public void RemoveDefaultTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddDefaultTemplates().RemoveDefaultTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);
		ParseOutcome paloAlto = SystemInfo(provider);
		ParseOutcome juniper = Version(provider);
		ParseOutcome fortinet = Status(provider);
		ParseOutcome huawei = Vrp(provider);
		ParseOutcome linux = Pve(provider);
		ParseOutcome arista = Eos(provider);
		ParseOutcome cisco = Ios(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, paloAlto.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, paloAlto.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, juniper.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, juniper.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, fortinet.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, fortinet.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, huawei.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, huawei.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, linux.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, linux.Error);
		foreach (string platform in (string[])[VYOS, VYATTA_VYOS, BROCADE_VYOS])
		{
			ParseOutcome vyos = Arp(provider, platform);
			Assert.Equal(ParseStatus.TemplateNotFound, vyos.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, vyos.Error);
		}

		Assert.Equal(ParseStatus.TemplateNotFound, arista.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, arista.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, cisco.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, cisco.Error);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies the sequence of a host: the default templates added twice are one pack for each package that is served, and removing them once removes all the packs.
	/// </summary>
	/// <param name="remove">Whether the sequence ends with the removal.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddDefaultTemplatesTwice_ThenOptionallyRemove_ServesThePackOrNothing(bool remove)
	{
		// Arrange
		ServiceCollection services = Host(templates =>
		{
			_ = templates.AddDefaultTemplates().AddDefaultTemplates();
			if (remove)
			{
				_ = templates.RemoveDefaultTemplates();
			}
		});

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);
		ParseOutcome paloAlto = SystemInfo(provider);
		ParseOutcome juniper = Version(provider);
		ParseOutcome fortinet = Status(provider);
		ParseOutcome huawei = Vrp(provider);
		ParseOutcome linux = Pve(provider);
		ParseOutcome arista = Eos(provider);
		ParseOutcome cisco = Ios(provider);

		// Assert
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, outcome.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, paloAlto.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, juniper.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, fortinet.Status);
		Assert.Equal(ParseStatus.TemplateNotFound, huawei.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, linux.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, Arp(provider, VYOS).Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, Arp(provider, VYATTA_VYOS).Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, Arp(provider, BROCADE_VYOS).Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, arista.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, cisco.Status);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the umbrella serves the packs of every vendor package that is not experimental, and none for a VRP command: a host that adds the default templates parses the output of a MikroTik command with the template of the MikroTik package, the output of a PAN-OS command with the
	/// template of the PaloAlto package, the output of a Junos command with the template of the Juniper package, the output of a FortiOS command with the template of the Fortinet package, the output of a VRP command with the template of the Huawei package, the output of a Proxmox command with the template of the Linux package, the output of an ARP command, under each of the three names of the platform, with the template of the Vyos package, the output of an EOS command with the template of the Arista package and the output of an IOS version listing with the template of the Cisco package, and the host has no finding.
	/// </summary>
	[Fact]
	public void AddDefaultTemplates_OnTheRealEngine_ServesTheTemplatesOfEveryDefaultVendorPackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddDefaultTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome mikroTik = Identity(provider);
		ParseOutcome paloAlto = SystemInfo(provider);
		ParseOutcome juniper = Version(provider);
		ParseOutcome fortinet = Status(provider);
		ParseOutcome huawei = Vrp(provider);
		ParseOutcome linux = Pve(provider);
		ParseOutcome arista = Eos(provider);
		ParseOutcome cisco = Ios(provider);

		// Assert
		Assert.Equal("textextract:name=lab-router", AnswerOf(mikroTik));
		Assert.Equal("textextract:lab-fw", FieldAnswerOf(paloAlto, "hostname"));
		Assert.Equal("textextract:lab-rtr", FieldAnswerOf(juniper, "hostname"));
		Assert.Equal("textextract:lab-fw", FieldAnswerOf(fortinet, "hostname"));
		Assert.Equal(ParseStatus.TemplateNotFound, huawei.Status);
		Assert.Equal("textextract:7.4-3", FieldAnswerOf(linux, "proxmox_version"));
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(provider, VYOS), "ip_address"));
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(provider, VYATTA_VYOS), "ip_address"));
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(provider, BROCADE_VYOS), "ip_address"));
		Assert.Equal("textextract:lab-sw", FieldAnswerOf(arista, "hostname"));
		Assert.Equal("textextract:15.2(4)E7", FieldAnswerOf(cisco, "version"));
		Assert.Empty(Findings(provider));
	}
}
