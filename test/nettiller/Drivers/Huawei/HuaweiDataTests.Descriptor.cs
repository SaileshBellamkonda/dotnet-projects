// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

public sealed partial class HuaweiDataTests
{
	/// <summary>
	/// Verifies the fingerprint of the platform of VRP with fixed literals: one signature, the reply to <c>display version</c> read as a command reply, matched without regard to letter case, with the long form of the banner and the short form with the registered-mark
	/// sign spelled <c>(R)</c> as alternatives, at the priority of a fingerprint that the more specific platform shares; the alias resolves to the same platform.
	/// </summary>
	[Fact]
	public void Detection_OfVrp_HoldsTheDisplayVersionSignatureAtTheSharedPriority()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddHuaweiDrivers());

		// Act
		bool described = registry.TryGetPlatform(VRP, out PlatformDescriptor? platform);
		bool aliasDescribed = registry.TryGetPlatform(ALIAS, out PlatformDescriptor? viaAlias);

		// Assert
		Assert.True(described);
		DetectionSignature banner = Assert.Single(platform!.Detection);
		Assert.Equal(DetectionSource.Command, banner.Source);
		Assert.Equal("display version", banner.Command);
		Assert.Equal(@"Huawei Versatile Routing Platform Software|VRP \(R\) software", banner.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, banner.Options);
		Assert.Equal(75, banner.Priority);
		Assert.True(aliasDescribed);
		Assert.Same(platform, viaAlias);
	}

	/// <summary>
	/// Verifies the fingerprint of the platform of VRPv8 with fixed literals: one signature, the same command, the short banner with a version whose number is 8 and is not followed by another digit, matched without regard to letter case, at the priority of a fingerprint that
	/// only the platform prints, which is strictly above the priority of the platform it refines.
	/// </summary>
	[Fact]
	public void Detection_OfVrpv8_HoldsTheVersionEightSignatureAtTheSpecificPriority()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddHuaweiDrivers());

		// Act
		bool described = registry.TryGetPlatform(VRPV8, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		DetectionSignature banner = Assert.Single(platform!.Detection);
		Assert.Equal(DetectionSource.Command, banner.Source);
		Assert.Equal("display version", banner.Command);
		Assert.Equal(@"VRP \(R\) software, Version 8(?![0-9])", banner.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, banner.Options);
		Assert.Equal(90, banner.Priority);
		Assert.Equal(75, DetectionSignature.SHARED_PRIORITY);
		Assert.Equal(90, DetectionSignature.SPECIFIC_PRIORITY);
	}

	/// <summary>
	/// Verifies the detection end to end for each reply to <c>display version</c> of the table: the registry of a host that added both drivers reports the platforms that the reply identifies with their accuracy (the specific platform first for a version 8 banner, which the
	/// platform of VRP shares) and no candidate for the look-alikes, and the registry of a host that did not add the drivers reports no candidate for any of them, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="reply">The reply of the device to <c>display version</c>.</param>
	/// <param name="candidates">The candidates as "device type:accuracy", comma separated, in the order reported; empty for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[MemberData(nameof(ReplyRows))]
	public async Task Detect_AReplyToDisplayVersion_IsReportedOnlyByAHostThatAddedTheDrivers(string reply, string candidates)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		ArgumentNullException.ThrowIfNull(candidates);
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddHuaweiDrivers());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, reply);
		DeviceTypeDetectionResult missed = await DetectAsync(without, reply);

		// Assert
		Assert.Equal(candidates, string.Join(',', found.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}")));
		Assert.Equal(candidates.Length == 0 ? null : candidates[..candidates.IndexOf(':', StringComparison.Ordinal)], found.BestMatch);
		Assert.Empty(missed.Candidates);
		Assert.NotEqual("huawei", missed.BestMatch);
		Assert.NotEqual("huawei_vrpv8", missed.BestMatch);
	}

	/// <summary>
	/// Verifies that a host that added the driver of VRP only reports the platform of VRP for a version 8 banner, and a host that added the driver of VRPv8 only reports the platform of VRPv8 for it and nothing for a banner of an earlier version: each fingerprint comes with the
	/// verb of its own driver.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Detect_AVersionEightBanner_IsReportedByTheDriverThatWasAddedAndNoOtherPlatform()
	{
		// Arrange
		const string VERSION_8 = "VRP (R) software, Version 8.180 (CE6850 V200R019C10SPC800)";
		const string VERSION_5 = "VRP (R) software, Version 5.170 (S5720 V200R011C10SPC600)";

		// Act
		DeviceTypeDetectionResult vrpOnly = await DetectAsync(RegistryOf(static drivers => drivers.AddHuaweiDriver()), VERSION_8);
		DeviceTypeDetectionResult vrpv8Only = await DetectAsync(RegistryOf(static drivers => drivers.AddHuaweiVrpv8Driver()), VERSION_8);
		DeviceTypeDetectionResult vrpv8OnlyOld = await DetectAsync(RegistryOf(static drivers => drivers.AddHuaweiVrpv8Driver()), VERSION_5);

		// Assert
		Assert.Equal([new DeviceTypeMatch("huawei", 75)], vrpOnly.Candidates);
		Assert.Equal([new DeviceTypeMatch("huawei_vrpv8", 90)], vrpv8Only.Candidates);
		Assert.Empty(vrpv8OnlyOld.Candidates);
	}

	/// <summary>
	/// Verifies the description of the platform of VRP with fixed literals: the name <c>huawei</c>, the one alias <c>huawei_vrp</c>, the config family <c>vrp</c> (so the family is the one of this platform and not every family), the two logins that the platform accepts (the
	/// login of the transport and the dialog in the session), and the template platform that its templates are filed under.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrp_HasTheNameTheAliasTheFamilyTheLoginsAndTheTemplatePlatform()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf(VRP);

		// Assert
		Assert.Equal("huawei", platform.Name);
		Assert.Equal(["huawei_vrp"], platform.Aliases);
		Assert.Equal("vrp", platform.ConfigFamily.Name);
		Assert.NotEqual(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], platform.AcceptedLogins);
		Assert.Equal("huawei_vrp", platform.TemplatePlatform);
		Assert.Empty(platform.TemplateFallbackPlatforms);
	}

	/// <summary>
	/// Verifies the description of the platform of VRPv8 with fixed literals: the name <c>huawei_vrpv8</c>, no alias, the config family that stands for every family, the one login that the platform accepts (the login of the transport, with no dialog in the session), and the
	/// template platform of its own with the templates of VRP as the fallback.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrpv8_HasTheNameNoAliasTheFamilyOfEveryFamilyTheLoginAndTheFallbackTemplates()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf(VRPV8);

		// Assert
		Assert.Equal("huawei_vrpv8", platform.Name);
		Assert.Empty(platform.Aliases);
		Assert.Equal(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform.AcceptedLogins);
		Assert.Null(platform.DialogLogin);
		Assert.Equal("huawei_vrpv8", platform.TemplatePlatform);
		Assert.Equal(["huawei_vrp"], platform.TemplateFallbackPlatforms);
	}

	/// <summary>
	/// Verifies the dialog login of the platform of VRP with fixed literals: the patterns of the user-name and password questions, the user name written with the Enter key of the platform (no terminator of its own), the password written with the Enter key too, and no question
	/// that the dialog answers.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrp_HasTheDialogLoginLiterals()
	{
		// Arrange
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf(VRP).DialogLogin);

		// Assert
		Assert.Equal(@"(?:username|user name|login):[ \t]*\z", dialog.UserNamePattern);
		Assert.Equal(@"password:[ \t]*\z", dialog.PasswordPattern);
		Assert.Null(dialog.UserNameTerminator);
		Assert.Null(dialog.PasswordTerminator);
		Assert.Empty(dialog.Questions);
	}

	/// <summary>
	/// Verifies that both platforms wait five minutes for the end of a save, as a fixed literal.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public void Descriptor_OfTheTwoPlatforms_WaitsFiveMinutesForASave(string key) => Assert.Equal(TimeSpan.FromMinutes(5), PlatformOf(key).Timing.SaveTimeout);

	/// <summary>
	/// Verifies that the prompt of VRP is drawn whole on a line of its own and shows the view, so the reply to a mode command ends at the prompt that tells the mode, and that the prompt of VRPv8, which shows the state of the candidate, is the answer to a command and not a
	/// proof of the view: the reply prompt is trusted on VRP and not on VRPv8.
	/// </summary>
	[Fact]
	public void Descriptor_OfTheTwoPlatforms_DifferInTheTrustInTheReplyPromptOnly()
	{
		// Arrange
		PlatformDescriptor vrp = PlatformOf(VRP);
		PlatformDescriptor vrpv8 = PlatformOf(VRPV8);

		// Assert
		Assert.True(vrp.Prompt.TrustsReplyPrompt);
		Assert.False(vrpv8.Prompt.TrustsReplyPrompt);
		Assert.Equal(vrp.Prompt.Pattern, vrpv8.Prompt.Pattern);
		Assert.Equal(vrp.Prompt.Terminators, vrpv8.Prompt.Terminators);
		Assert.Equal(vrp.Prompt.BasePromptLead, vrpv8.Prompt.BasePromptLead);
	}

	/// <summary>
	/// Verifies the rejections of VRP with fixed literals: one pattern, a line that starts after any blanks with <c>Error:</c>, evaluated case-exactly over lines, taken from the transcript of the scripted device, for the lines of a configuration send.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrp_HasTheOneRejectionPatternOfAConfigurationLine()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf(VRP);

		// Assert
		ErrorPattern rejection = Assert.Single(platform.ErrorPatterns);
		Assert.Equal(@"^[ \t]*Error:", rejection.Pattern);
		Assert.Equal(RegexOptions.Multiline, rejection.Options);
		Assert.Equal(ErrorScope.ConfigLine, rejection.Scope);
		Assert.Equal(PatternOrigin.Transcript, rejection.Origin);
		Assert.Equal("HuaweiScript transcript (RejectedConfig)", rejection.Source);
		Assert.Equal(CommitModel.Immediate, platform.Commit.Model);
		Assert.Null(platform.Commit.Command);
	}

	/// <summary>
	/// Verifies the rejections of VRPv8 with fixed literals: the pattern of VRP and a copy of it for the reply to a commit, with the text of a failed commit taken from its own transcript.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrpv8_HasTheRejectionPatternAndItsCopyForTheCommit()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf(VRPV8);

		// Assert
		Assert.Equal(3, platform.ErrorPatterns.Count);
		ErrorPattern line = platform.ErrorPatterns[0];
		ErrorPattern commit = platform.ErrorPatterns[1];
		Assert.Equal(@"^[ \t]*Error:", line.Pattern);
		Assert.Equal(RegexOptions.Multiline, line.Options);
		Assert.Equal(ErrorScope.ConfigLine, line.Scope);
		Assert.Equal(PatternOrigin.Transcript, line.Origin);
		Assert.Equal("HuaweiScript transcript (RejectedConfig)", line.Source);
		Assert.Equal(@"^[ \t]*Error:", commit.Pattern);
		Assert.Equal(RegexOptions.Multiline, commit.Options);
		Assert.Equal(ErrorScope.Commit, commit.Scope);
		Assert.Equal(PatternOrigin.Transcript, commit.Origin);
		Assert.Equal("HuaweiScript transcript (FailCommits)", commit.Source);
		ErrorPattern uncommitted = platform.ErrorPatterns[2];
		Assert.Equal("Uncommitted configurations found", uncommitted.Pattern);
		Assert.Equal(ErrorScope.Commit, uncommitted.Scope);
		Assert.Equal(PatternOrigin.Capture, uncommitted.Origin);
	}

	/// <summary>
	/// Verifies that the question <c>return</c> asks on VRPv8 is recognised in both recorded wordings at the end of the text only, and is answered <c>N</c>; VRP knows no such question.
	/// </summary>
	/// <param name="text">The text the device printed.</param>
	/// <param name="isQuestion">Whether the text is the question.</param>
	[Theory]
	[InlineData("Warning: Uncommitted configurations found. Are you sure to commit them before exiting? [Y(yes)/N(no)/C(cancel)]:", true)]
	[InlineData("Warning: Uncommitted configurations found, commit them before exiting? [Y(yes)/N(no)/C(cancel)]:", true)]
	[InlineData("Warning: Uncommitted configurations found, commit them before exiting? [Y(yes)/N(no)/C(cancel)]:C\r\n[*HUAWEI]", false)]
	[InlineData("Warning: Uncommitted configurations found.", false)]
	public void Descriptor_OfVrpv8_AnswersTheExitQuestionWithN(string text, bool isQuestion)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ConfigSpec config = Assert.IsAssignableFrom<ConfigSpec>(PlatformOf(VRPV8).Config);

		// Assert
		Assert.Equal(isQuestion, Regex.IsMatch(text, config.ExitRefusalPattern!));
		Assert.Equal("N", config.ExitRefusalCommand);
		Assert.Null(PlatformOf(VRP).Config!.ExitRefusalPattern);
	}
}
