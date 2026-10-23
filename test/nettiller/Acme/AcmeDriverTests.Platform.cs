// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <content>The platform data of the Acme driver: its description, its detection priorities, the commit comment rule, and the platform extension that a package attaches with its own owner.</content>
public sealed partial class AcmeDriverTests
{
	private const string EXTENSION_KEY = "acme.window";

	private static readonly string _owner = typeof(AcmeDriverTests).Assembly.GetName().Name!;

	private static ServiceProvider ProviderWith(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(configure);
		return services.BuildServiceProvider();
	}

	/// <summary>
	/// Verifies that the description of the Acme platform validates clean.
	/// </summary>
	[Fact]
	public void Validate_ForTheDescriptionOfTheAcmePlatform_ReportsNoViolation() => Assert.Empty(AcmePlatform.Descriptor.Validate());

	/// <summary>
	/// Verifies that the detection signatures of the platform rank at the two priorities of the cross-package contract: 90 for the fingerprint only the platform prints, 75 for the one a family prints.
	/// </summary>
	[Fact]
	public void Detection_OfTheAcmePlatform_RanksTheSpecificSignatureAt99AndTheSharedOneAt95()
	{
		// Act
		int[] priorities = [.. AcmePlatform.Descriptor.Detection.Select(static signature => signature.Priority)];

		// Assert
		Assert.Equal([90, 75], priorities);
	}

	/// <summary>
	/// Verifies, for each comment, what the description of the commit says about it: a plain one is fine, an empty or missing one needs no check, and a quote or a control character is refused with a fixed sentence that never quotes it.
	/// </summary>
	/// <param name="comment">The comment.</param>
	/// <param name="expected">The sentence, or <see langword="null"/> when the comment can be used.</param>
	[Theory]
	[InlineData(null, null)]
	[InlineData("", null)]
	[InlineData("ticket 42", null)]
	[InlineData("say \"no\"", "The commit comment must not contain control characters or any of the characters \".")]
	[InlineData("two\nlines", "The commit comment must not contain control characters or any of the characters \".")]
	public void CommentProblem_ForTheCommitOfTheAcmePlatform_NamesTheRuleOrNothing(string? comment, string? expected) => Assert.Equal(expected, AcmePlatform.Descriptor.Commit.CommentProblem(comment));

	/// <summary>
	/// Verifies that a platform whose commit has no comment feature refuses every comment with the sentence that says so.
	/// </summary>
	[Fact]
	public void CommentProblem_ForACommitWithoutTheCommentFeature_SaysThePlatformTakesNoComment()
	{
		// Arrange
		CommitSpec spec = new() { Model = CommitModel.Immediate };

		// Act
		string? problem = spec.CommentProblem("anything");

		// Assert
		Assert.Equal("The platform does not take a commit comment.", problem);
	}

	/// <summary>
	/// Verifies that a package attaches platform data to a platform with its own owner through the public form: the extension is in the description the registry holds.
	/// </summary>
	[Fact]
	public void AddExtension_WithTheOwnerOfThePackage_AttachesTheExtensionToThePlatform()
	{
		// Arrange
		using ServiceProvider provider = ProviderWith(static drivers =>
		{
			_ = drivers.AddDriver(AcmePlatform.Descriptor, static () => new AcmeDriver());
			DriverOperations.AddExtension(drivers, _owner, AcmePlatform.NAME, new AcmeWindowExtension(EXTENSION_KEY, 10));
		});

		// Act
		bool found = provider.GetRequiredService<DeviceDriverRegistry>().TryGetPlatform(AcmePlatform.NAME, out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.True(platform!.TryGetExtension(EXTENSION_KEY, out AcmeWindowExtension? extension));
		Assert.Equal(10, extension.Window);
	}

	/// <summary>
	/// Verifies that the same package replaces the extension it attached with the public update form: the registry holds the new value.
	/// </summary>
	[Fact]
	public void UpdateExtension_WithTheOwnerThatAttachedIt_ReplacesTheValue()
	{
		// Arrange
		using ServiceProvider provider = ProviderWith(static drivers =>
		{
			_ = drivers.AddDriver(AcmePlatform.Descriptor, static () => new AcmeDriver());
			DriverOperations.AddExtension(drivers, _owner, AcmePlatform.NAME, new AcmeWindowExtension(EXTENSION_KEY, 10));
			DriverOperations.UpdateExtension(drivers, _owner, AcmePlatform.NAME, new AcmeWindowExtension(EXTENSION_KEY, 20));
		});

		// Act
		bool found = provider.GetRequiredService<DeviceDriverRegistry>().TryGetPlatform(AcmePlatform.NAME, out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.True(platform!.TryGetExtension(EXTENSION_KEY, out AcmeWindowExtension? extension));
		Assert.Equal(20, extension.Window);
	}

	/// <summary>A platform extension of the Acme package: a window size that the package reads from the platform.</summary>
	/// <param name="Key">The key the extension reports.</param>
	/// <param name="Window">The window size.</param>
	private sealed record AcmeWindowExtension(string Key, int Window) : IPlatformExtension
	{
		/// <inheritdoc/>
		public void Validate(string path, ICollection<PlatformViolation> violations)
		{
			ArgumentNullException.ThrowIfNull(path);
			ArgumentNullException.ThrowIfNull(violations);

			if (Window <= 0)
			{
				violations.Add(new PlatformViolation(path + ".Window", "The window must be positive."));
			}
		}
	}
}
