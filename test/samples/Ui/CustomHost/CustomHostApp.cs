// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Ui.CustomHost.Selenium;

/// <summary>
/// The sample on a real Kestrel port over https, with a local identity provider and the workflow API it is given.
/// </summary>
/// <remarks>
/// The configuration arrives as environment variables, because the sample reads it before a factory can add a source of
/// its own. They belong to the whole process, so every test class that starts the sample is in <see cref="CustomHostCollection"/>.
/// </remarks>
internal sealed class CustomHostApp : IAsyncDisposable
{
	/// <summary>The display name of the user who signs in.</summary>
	public const string USER_NAME = "Alice Example";

	private readonly RSA _signingKey;
	private readonly X509Certificate2 _certificate;
	private readonly LocalTestIdentityProvider _identityProvider;
	private readonly Factory _factory;
	private readonly Dictionary<string, string?> _previousVariables;

	private CustomHostApp(RSA signingKey, X509Certificate2 certificate, LocalTestIdentityProvider identityProvider, Factory factory, Dictionary<string, string?> previousVariables)
	{
		_signingKey = signingKey;
		_certificate = certificate;
		_identityProvider = identityProvider;
		_factory = factory;
		_previousVariables = previousVariables;
	}

	/// <summary>Gets the address of the sample.</summary>
	public Uri BaseAddress => _factory.ClientOptions.BaseAddress;

	/// <summary>Starts the identity provider and the sample.</summary>
	/// <param name="workflowApi">The workflow API of the sample.</param>
	/// <returns>The running sample.</returns>
	/// <remarks>
	/// A start that fails stops what it started and gives the variables back as they were, so that the next test does not meet
	/// the configuration of this one.
	/// </remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned application owns what is created here; a failure disposes it in the catch.")]
	public static CustomHostApp Start(Uri workflowApi)
	{
		RSA signingKey = RSA.Create(2048);
		LocalTestIdentityProvider? identityProvider = null;
		X509Certificate2? certificate = null;
		Factory? factory = null;
		Dictionary<string, string?> previous = new(StringComparer.Ordinal);

		try
		{
			identityProvider = new LocalTestIdentityProvider { DisplayName = USER_NAME };
			Uri authority = identityProvider.StartOnRealKestrelServer(new RsaSecurityKey(signingKey) { KeyId = "test-key" }, "https://local-test-idp", "default-api");

			Dictionary<string, string> variables = new(StringComparer.Ordinal)
			{
				// Development serves the static assets of the referenced projects from where they are built.
				["ASPNETCORE_ENVIRONMENT"] = "Development",
				["Authentication__Mode"] = "Oidc",
				["Authentication__Oidc__Authority"] = authority.AbsoluteUri,
				["Authentication__Oidc__ClientId"] = "custom-host-sample",
				["Authentication__Oidc__ClientSecret"] = "unused-in-tests",
				["Authentication__Oidc__Scope"] = "openid profile",
				["WorkflowApi__BaseAddress"] = workflowApi.AbsoluteUri,
			};

			foreach ((string name, string value) in variables)
			{
				previous[name] = Environment.GetEnvironmentVariable(name);
				Environment.SetEnvironmentVariable(name, value);
			}

			certificate = TestCertificate.CreateForLoopback();
			X509Certificate2 served = certificate;
			factory = new Factory();
			factory.UseKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(served)));
			factory.StartServer();

			return new CustomHostApp(signingKey, certificate, identityProvider, factory, previous);
		}
		catch
		{
			factory?.Dispose();
			Restore(previous);
			certificate?.Dispose();
			Release(identityProvider);
			signingKey.Dispose();
			throw;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _factory.DisposeAsync().ConfigureAwait(false);
		await _identityProvider.DisposeAsync().ConfigureAwait(false);

		Restore(_previousVariables);
		_certificate.Dispose();
		_signingKey.Dispose();
	}

	// Gives each variable the value it had before the sample set it, which is no value when it had none.
	private static void Restore(Dictionary<string, string?> previous)
	{
		foreach ((string name, string? value) in previous)
		{
			Environment.SetEnvironmentVariable(name, value);
		}
	}

	[SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits",
		Justification = "Start is synchronous and a start that failed has nobody to await for it: what it began is stopped before the failure goes on.")]
	private static void Release(LocalTestIdentityProvider? disposable) => disposable?.DisposeAsync().AsTask().GetAwaiter().GetResult();

	// The sample as it is, except that it accepts an identity provider on plain http, which a real one must not.
	private sealed class Factory : WebApplicationFactory<Program>
	{
		/// <inheritdoc/>
		protected override void ConfigureWebHost(IWebHostBuilder builder)
		{
			ArgumentNullException.ThrowIfNull(builder);

			builder.ConfigureLogging(static logging =>
			{
				// Qualified: Selenium has a LogLevel of its own.
				logging.AddFilter("Microsoft", Microsoft.Extensions.Logging.LogLevel.Warning);
				logging.AddFilter("System", Microsoft.Extensions.Logging.LogLevel.Warning);
			});

			builder.ConfigureTestServices(static services => services.Configure<OpenIdConnectOptions>(
				OpenIdConnectDefaults.AuthenticationScheme,
				static oidc => oidc.RequireHttpsMetadata = false));
		}
	}
}
