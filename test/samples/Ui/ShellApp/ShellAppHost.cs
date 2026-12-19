// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// The sample on a real Kestrel port, with a local identity provider that signs in <see cref="USER_NAME"/>.
/// </summary>
/// <remarks>
/// <para>
/// The sample is served over https with a certificate made for the test, so that its secure cookies behave as they would
/// in production. The configuration arrives as environment variables, because the sample reads it before a factory can add
/// a source of its own.
/// </para>
/// </remarks>
internal sealed class ShellAppHost : IAsyncDisposable
{
	/// <summary>The display name of the user who signs in.</summary>
	public const string USER_NAME = "Alice Example";

	/// <summary>The role of the user who signs in.</summary>
	public const string USER_ROLE = "operator";

	/// <summary>The subject of the user who signs in, which is what an API records the user as.</summary>
	public const string USER_SUBJECT = "alice";

	// Long enough for a host that is busy, short enough that four requests to a host that is not there cost little.
	private static readonly TimeSpan _probeTimeout = TimeSpan.FromSeconds(5);

	private readonly X509Certificate2 _certificate;
	private readonly ShellAppFactory _factory;
	private readonly Dictionary<string, string?> _previousVariables;
	private readonly ShellIdentityProvider _identityProvider;
	private readonly bool _ownsIdentityProvider;
	private readonly StubWorkflowApi? _unavailableApi;
	private readonly Stopwatch _running;

	private ShellAppHost(X509Certificate2 certificate, ShellIdentityProvider identityProvider, bool ownsIdentityProvider, StubWorkflowApi? unavailableApi, ShellAppFactory factory, Dictionary<string, string?> previousVariables, Stopwatch running)
	{
		_certificate = certificate;
		_identityProvider = identityProvider;
		_ownsIdentityProvider = ownsIdentityProvider;
		_unavailableApi = unavailableApi;
		_factory = factory;
		_previousVariables = previousVariables;
		_running = running;
		StartDuration = running.Elapsed;
	}

	/// <summary>Gets the identity provider.</summary>
	public LocalTestIdentityProvider IdentityProvider => _identityProvider.Provider;

	/// <summary>Gets the address of the sample.</summary>
	public Uri BaseAddress => _factory.ClientOptions.BaseAddress;

	/// <summary>Gets how long the host has been running, counted from the start of <see cref="Start"/>.</summary>
	public TimeSpan Running => _running.Elapsed;

	/// <summary>Gets how long <see cref="Start"/> took, with the identity provider and the stand-in for the API.</summary>
	public TimeSpan StartDuration { get; }

	/// <summary>Starts the identity provider, unless one is given, and the sample.</summary>
	/// <param name="renderMode">The render mode the sample is configured with.</param>
	/// <param name="workflowApi">The workflow API of the sample, or <see langword="null"/> for an API that is down: it refuses every call at once.</param>
	/// <param name="identityProvider">The provider to sign in against, which the caller disposes; <see langword="null"/> for one of the host's own.</param>
	/// <param name="apiScopes">The scopes the sample asks for at sign-in for its workflow API, separated by spaces; <see langword="null"/> for none.</param>
	/// <param name="useFontCdn">Whether the shell asks the font service for its fonts, with the copies of its package to fall back on; the tests leave it off.</param>
	/// <returns>The running host.</returns>
	/// <remarks>
	/// A start that fails stops what it started and gives the variables back as they were, so that the next test does not meet
	/// the configuration of this one.
	/// </remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned host owns what is created here; a failure disposes it in the catch.")]
	public static ShellAppHost Start(UiRenderMode renderMode, Uri? workflowApi = null, ShellIdentityProvider? identityProvider = null, string? apiScopes = null, bool useFontCdn = false)
	{
		Stopwatch running = Stopwatch.StartNew();
		ShellIdentityProvider provider = identityProvider ?? ShellIdentityProvider.Start();
		StubWorkflowApi? unavailableApi = null;
		X509Certificate2? certificate = null;
		ShellAppFactory? factory = null;
		Dictionary<string, string?> previous = new(StringComparer.Ordinal);

		try
		{
			// Not an address that nothing listens on: a network may drop the packets to it, and a page that waits for the API then waits for its timeout.
			unavailableApi = workflowApi is null ? StubWorkflowApi.StartUnavailable() : null;

			Dictionary<string, string> variables = new(StringComparer.Ordinal)
			{
				// Development serves the static assets of the referenced projects from where they are built.
				["ASPNETCORE_ENVIRONMENT"] = "Development",
				// The tests need no network, unless one asks for the font service: the fonts come from the shell's package, not from Google Fonts.
				["Ui__UseFontCdn"] = useFontCdn ? "true" : "false",
				["Ui__RenderMode"] = renderMode.ToString(),
				["Authentication__Mode"] = "Oidc",
				["Authentication__Oidc__Authority"] = provider.Authority.AbsoluteUri,
				["Authentication__Oidc__ClientId"] = "shell-sample",
				["Authentication__Oidc__ClientSecret"] = "unused-in-tests",
				["Authentication__Oidc__Scope"] = "openid profile",
				// Without an API the workflow screens stay out of the navigation.
				["WorkflowApi__BaseAddress"] = (workflowApi ?? unavailableApi!.BaseAddress).AbsoluteUri,
			};

			if (apiScopes is not null)
			{
				variables["WorkflowApi__Scopes"] = apiScopes;
			}

			if (useFontCdn)
			{
				// The content security policy of the host allows no other address than its own; a host that uses the service names it.
				variables["Ui__SecurityHeaders__AdditionalStyleSources__0"] = "https://fonts.googleapis.com";
				variables["Ui__SecurityHeaders__AdditionalFontSources__0"] = "https://fonts.gstatic.com";
			}

			foreach ((string name, string value) in variables)
			{
				previous[name] = Environment.GetEnvironmentVariable(name);
				Environment.SetEnvironmentVariable(name, value);
			}

			certificate = TestCertificate.CreateForLoopback();
			X509Certificate2 served = certificate;
			factory = new ShellAppFactory();
			factory.UseKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(served)));
			factory.StartServer();

			return new ShellAppHost(certificate, provider, identityProvider is null, unavailableApi, factory, previous, running);
		}
		catch
		{
			factory?.Dispose();
			Restore(previous);
			certificate?.Dispose();
			Release(unavailableApi);

			if (identityProvider is null)
			{
				Release(provider);
			}

			throw;
		}
	}

	/// <summary>Reads a file that the sample serves, as a client that trusts the certificate of this host and no other.</summary>
	/// <param name="path">The path of the file, relative to the address of the sample.</param>
	/// <param name="cancellationToken">A token to stop reading.</param>
	/// <returns>A task that completes with the content of the file.</returns>
	/// <remarks>The read is canceled through <paramref name="cancellationToken"/>.</remarks>
	public async Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		using HttpClientHandler handler = new() { ServerCertificateCustomValidationCallback = (_, presented, _, _) => IsThisCertificate(presented) };
		using HttpClient client = new(handler) { BaseAddress = BaseAddress };

		return await client.GetByteArrayAsync(new Uri(path, UriKind.Relative), cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Asks the sample, its static files, its forwarder for the API and the identity provider whether they answer, as a client
	/// of this process that trusts the certificate of this host and no other. It blocks, for at most the time of a request to
	/// each, because it is made once a test has failed, from the synchronous waits of the browser.
	/// </summary>
	/// <returns>One answer for each address: the status, or what went wrong.</returns>
	/// <remarks>It sends no request that changes anything and follows no redirect, so that a redirect counts as an answer.</remarks>
	public IReadOnlyList<ShellFailureReport.HostProbe> Probe()
	{
		using HttpClientHandler handler = new()
		{
			AllowAutoRedirect = false,
			ServerCertificateCustomValidationCallback = (_, presented, _, _) => IsThisCertificate(presented),
		};
		using HttpClient client = new(handler) { Timeout = _probeTimeout };

		return
		[
			Probe(client, BaseAddress),
			Probe(client, new Uri(BaseAddress, "_framework/blazor.web.js")),
			// An anonymous call is refused by the forwarder itself, whatever API it names.
			Probe(client, new Uri(BaseAddress, $"{UiHostEndpoints.GetForwarderPath("workflow")}v1/api/default")),
			Probe(client, new Uri(_identityProvider.Authority, ".well-known/openid-configuration")),
		];
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _factory.DisposeAsync().ConfigureAwait(false);

		if (_unavailableApi is not null)
		{
			await _unavailableApi.DisposeAsync().ConfigureAwait(false);
		}

		if (_ownsIdentityProvider)
		{
			await _identityProvider.DisposeAsync().ConfigureAwait(false);
		}

		Restore(_previousVariables);
		_certificate.Dispose();
	}

	// Gives each variable the value it had before the host set it, which is no value when it had none.
	private static void Restore(Dictionary<string, string?> previous)
	{
		foreach ((string name, string? value) in previous)
		{
			Environment.SetEnvironmentVariable(name, value);
		}
	}

	[SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits",
		Justification = "Start is synchronous and a start that failed has nobody to await for it: what it began is stopped before the failure goes on.")]
	private static void Release(IAsyncDisposable? disposable) => disposable?.DisposeAsync().AsTask().GetAwaiter().GetResult();

	private bool IsThisCertificate(X509Certificate2? presented)
		=> presented is not null && string.Equals(presented.Thumbprint, _certificate.Thumbprint, StringComparison.Ordinal);

	private static ShellFailureReport.HostProbe Probe(HttpClient client, Uri address)
	{
		long started = Stopwatch.GetTimestamp();
		string outcome;

		try
		{
			using HttpRequestMessage request = new(HttpMethod.Get, address);
			using HttpResponseMessage response = client.Send(request, HttpCompletionOption.ResponseHeadersRead);
			string redirect = response.Headers.Location is { } location
				? $" to {(location.IsAbsoluteUri ? location.GetLeftPart(UriPartial.Path) : location.OriginalString)}"
				: string.Empty;
			outcome = $"{(int)response.StatusCode} {response.ReasonPhrase}{redirect}";
		}
		catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
		{
			outcome = $"{exception.GetType().Name}: {exception.Message}";
		}

		return new ShellFailureReport.HostProbe(address.AbsoluteUri, outcome, Stopwatch.GetElapsedTime(started));
	}
}
