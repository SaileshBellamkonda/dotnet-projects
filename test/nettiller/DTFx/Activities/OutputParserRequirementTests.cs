// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests of the start-up check of the activities: a credential domain that has neither a template engine nor an output parser of the host fails the validation at start with fixed text, a host that chose a parser or an engine starts, and the check
/// leaves the validation of the options of NetTiller to the host.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OutputParserRequirementTests
{
	private const string MESSAGE = "The NetTiller activities need a template engine or an output parser, and neither is registered. Call UseTextExtractTemplates (or the verb of another template engine), or choose a parser with UseOutputParser.";

	private static ServiceProvider Build(Action<IServiceCollection> configure)
	{
		ServiceCollection services = new();
		configure(services);

		// The host chose its drivers, so the failure of a missing driver never joins the one under test.
		_ = services.AddNetTillerWithDefaultDrivers();
		return services.BuildServiceProvider();
	}

	// The failures that the validation at the start of a host reports, which is what a Generic Host runs.
	private static string[] StartupFailures(ServiceProvider provider)
	{
		try
		{
			provider.GetRequiredService<IStartupValidator>().Validate();
			return [];
		}
		catch (OptionsValidationException failure)
		{
			return [.. failure.Failures];
		}
		catch (AggregateException failure)
		{
			return [.. failure.InnerExceptions.OfType<OptionsValidationException>().SelectMany(static inner => inner.Failures)];
		}
	}

	/// <summary>Verifies that a host with neither a template engine nor an output parser fails at start with the fixed text, once, and that the registration of the activities registers no parser itself.</summary>
	[Fact]
	public void AddNetTillerActivities_WithNeitherAnEngineNorAParser_FailsAtStartWithTheFixedText()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		_ = services.AddNetTillerWithDefaultDrivers();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Equal([MESSAGE], failures);
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ICliOutputParser));
	}

	/// <summary>Verifies that repeating the registration reports the failure once.</summary>
	[Fact]
	public void AddNetTillerActivities_Repeated_FailsOnce()
	{
		// Arrange
		using ServiceProvider provider = Build(static services =>
		{
			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Equal([MESSAGE], failures);
	}

	/// <summary>Verifies that a host that chose its own output parser starts, whichever is registered first.</summary>
	/// <param name="parserFirst">Whether the host chose the parser before it registered the activities.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddNetTillerActivities_WithAParserOfTheHost_Starts(bool parserFirst)
	{
		// Arrange
		using ServiceProvider provider = Build(services =>
		{
			if (parserFirst)
			{
				_ = services.AddNetTiller().UseOutputParser<HostParser>();
			}

			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
			if (!parserFirst)
			{
				_ = services.AddNetTiller().UseOutputParser<HostParser>();
			}
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>Verifies that a host with a template engine starts, whichever is registered first.</summary>
	/// <param name="engineFirst">Whether the host selected the engine before it registered the activities.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddNetTillerActivities_WithATemplateEngine_Starts(bool engineFirst)
	{
		// Arrange
		using ServiceProvider provider = Build(services =>
		{
			if (engineFirst)
			{
				_ = services.AddNetTiller().UseTextExtractTemplates(static _ => { });
			}

			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
			if (!engineFirst)
			{
				_ = services.AddNetTiller().UseTextExtractTemplates(static _ => { });
			}
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>Verifies that a credential domain with a service key is satisfied by the parser of its own, or else by the default one, and that it fails when neither exists, while the default domain is judged by the default parser only.</summary>
	[Fact]
	public void AddNetTillerActivities_ForCredentialDomains_AsksTheKeyedParserThenTheDefaultOne()
	{
		// Arrange
		using ServiceProvider neither = Build(static services => services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("lab")));
		using ServiceProvider defaultEngine = Build(static services =>
		{
			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("lab"));
			_ = services.AddNetTiller().UseTextExtractTemplates(static _ => { });
		});
		using ServiceProvider keyedParser = Build(static services =>
		{
			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("lab"));
			_ = services.AddNetTiller(serviceKey: "lab").UseOutputParser<HostParser>();
		});
		using ServiceProvider keyedParserOnly = Build(static services =>
		{
			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
			_ = services.AddNetTiller(serviceKey: "lab").UseOutputParser<HostParser>();
		});

		// Act & Assert
		Assert.Equal([MESSAGE], StartupFailures(neither));
		Assert.Empty(StartupFailures(defaultEngine));
		Assert.Empty(StartupFailures(keyedParser));
		Assert.Equal([MESSAGE], StartupFailures(keyedParserOnly));
	}

	/// <summary>Verifies that only the credential domains of the registration are checked: another domain of the container that has no parser is not reported.</summary>
	[Fact]
	public void AddNetTillerActivities_DoesNotCheckAnotherCredentialDomain()
	{
		// Arrange
		using ServiceProvider provider = Build(static services =>
		{
			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
			_ = services.AddNetTiller().UseTextExtractTemplates(static _ => { });
			_ = services.AddNetTiller(serviceKey: "other");
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>Verifies that the check does not switch on the validation of the options of NetTiller: with <c>validateOptionsOnStart</c> off, an invalid port is not reported at start, and only the missing parser is.</summary>
	[Fact]
	public void AddNetTillerActivities_LeavesTheValidationOfTheOptionsOfNetTillerToTheHost()
	{
		// Arrange
		using ServiceProvider provider = Build(static services =>
		{
			_ = services.AddNetTiller(static options => options.Port = 0);
			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Equal([MESSAGE], failures);
	}

	/// <summary>
	/// Verifies that the check of a credential domain with a service key does not build what it asks about: a keyed host whose template directory is missing starts, because a parser is registered for the domain, and the failure comes at the first
	/// resolution of the keyed parser, when the keyed provider is first needed.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_ForAKeyedDomainWithAMissingTemplateDirectory_StartsAndTheKeyedParserFailsWhenItIsFirstResolved()
	{
		// Arrange
		string missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "absent");
		using ServiceProvider provider = Build(services =>
		{
			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("lab"));
			_ = services.AddNetTiller().UseTextExtractTemplates(static _ => { }, options => options.TemplateDirectory = missing);
			_ = services.AddNetTiller(serviceKey: "lab").AddTemplateProvider(new NoTemplateProvider());
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Empty(failures);
		_ = Assert.Throws<DirectoryNotFoundException>(() => provider.GetRequiredKeyedService<ICliOutputParser>("lab"));
	}

	/// <summary>
	/// Verifies that a keyed host that added a template provider and no engine gets its one failure from the feature requirement and not from this check: the provider verb registered the keyed parser of the domain, so the check is satisfied and its fixed text
	/// is absent.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_ForAKeyedDomainWithAProviderAndNoEngine_FailsOnlyThroughTheRequirement()
	{
		// Arrange
		using ServiceProvider provider = Build(services =>
		{
			services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("lab"));
			_ = services.AddNetTiller(serviceKey: "lab").AddTemplateProvider(new NoTemplateProvider());
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.DoesNotContain(MESSAGE, failures);
		Assert.Single(failures);
		Assert.Contains("'textextract' of the seam 'template-engine' is required", failures[0], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a container that cannot answer whether a parser is registered (it has neither the question for a registration nor the one for a keyed registration) is asked for the parser itself, for the default domain and for a domain with a service key, with the same
	/// fixed text when there is none.
	/// </summary>
	[Fact]
	public void Validate_WithAContainerThatCannotAnswerWhetherAParserIsRegistered_ResolvesTheParserInstead()
	{
		// Arrange
		OutputParserRequirement defaultOnly = new(new ResolveOnlyProvider(new HostParser(), null));
		OutputParserRequirement keyedOnly = new(new ResolveOnlyProvider(null, new HostParser()));
		OutputParserRequirement neither = new(new ResolveOnlyProvider(null, null));
		OutputParserRequirementOptions options = new();

		// Act
		ValidateOptionsResult defaultOnlyForDefault = defaultOnly.Validate(null, options);
		ValidateOptionsResult defaultOnlyForKeyed = defaultOnly.Validate("lab", options);
		ValidateOptionsResult keyedOnlyForDefault = keyedOnly.Validate(null, options);
		ValidateOptionsResult keyedOnlyForKeyed = keyedOnly.Validate("lab", options);
		ValidateOptionsResult neitherForDefault = neither.Validate(null, options);
		ValidateOptionsResult neitherForKeyed = neither.Validate("lab", options);

		// Assert
		Assert.True(defaultOnlyForDefault.Succeeded);
		Assert.True(defaultOnlyForKeyed.Succeeded);
		Assert.Equal(MESSAGE, Assert.Single(keyedOnlyForDefault.Failures!));
		Assert.True(keyedOnlyForKeyed.Succeeded);
		Assert.Equal(MESSAGE, Assert.Single(neitherForDefault.Failures!));
		Assert.Equal(MESSAGE, Assert.Single(neitherForKeyed.Failures!));
	}

	// A container that answers the two questions for the parser only (the default parser and the keyed one): it knows no question about registrations.
	private sealed class ResolveOnlyProvider(ICliOutputParser? defaultParser, ICliOutputParser? keyedParser) : IKeyedServiceProvider
	{
		public object? GetService(Type serviceType) => serviceType == typeof(ICliOutputParser) ? defaultParser : null;

		public object? GetKeyedService(Type serviceType, object? serviceKey) => serviceType == typeof(ICliOutputParser) ? keyedParser : null;

		public object GetRequiredKeyedService(Type serviceType, object? serviceKey) => GetKeyedService(serviceType, serviceKey) ?? throw new InvalidOperationException("No such service.");
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the tests.")]
	private sealed class NoTemplateProvider : ITextExtractTemplateProvider
	{
		public LibraryLookup? Find(string platform, string command) => null;

		public TemplateParseResult GetTemplate(string name) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the dependency injection container.")]
	private sealed class HostParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => new(ParseStatus.TemplateNotFound, []);
	}
}
