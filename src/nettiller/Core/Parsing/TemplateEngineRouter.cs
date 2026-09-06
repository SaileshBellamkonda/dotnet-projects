// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// The one <see cref="ICliOutputParser"/> of a container that has template engines: it routes every call to the engine that serves the platform of the call.
/// </summary>
/// <remarks>
/// <para>
/// The router exists only where an engine was registered (<see cref="TemplateEngineRegistration.AddTo"/>); a container without an engine resolves its parser as it always did. It reads the registrations once, when it is
/// created, so an engine that is registered later is not seen by a router that exists already. Each engine's parser is created from the factory of its registration the first time one of its platforms is parsed, once, and
/// never for an engine whose platforms are not asked: a registration belongs to one router, so its parser is created once whatever number of routers answer for its platforms. A creation that fails (the factory throws, or returns
/// <see langword="null"/>, or it asks the router for the parser it is creating) is not remembered: that call throws and the next call tries again. The router never disposes the parsers the factories return. The platforms are matched ignoring case. A platform that no
/// engine serves goes to the fallback when the router has one (the router of a keyed domain falls back to the router of the default domain); without a fallback it is a missing template, with no text of its own, which is what the callers get
/// when they have no platform to ask, so a caller that asks the fallbacks of a platform one after the other goes on to the next. A platform that two registrations list goes to the registration that claims it
/// explicitly, with a template pack that its engine reads and that a group verb did not add (<see cref="TemplatePackGroups.Mark"/>), and not to one that lists it as content of its own, a pack of a group included, whichever came first; of two claims of
/// the same kind, two explicit ones included, the registration that came later serves it, so the router is deterministic also where a problem was reported for the claims. The router reads the claims as the registrations recorded them
/// (<see cref="TemplateEngineRegistration.AddTo"/>), so a pack of a group has no claim for it to read.
/// </para>
/// <para>
/// The router of the default domain that holds exactly one registration sends every platform that no registration lists to that engine too, so a host with one engine is served as it was served before platforms were claimed: the engine
/// decides what it has for a platform, a directory, a provider or a template that is asked for by name included, and its own answer for a platform it has nothing for is the answer of the router. With two registrations or more a platform that
/// none lists stays a missing template, because the router cannot tell which engine to ask. The router of a keyed domain never does this: it asks its fallback.
/// </para>
/// </remarks>
internal sealed class TemplateEngineRouter : ICliOutputParser
{
	private const string NO_PARSER_MESSAGE = "A template engine was registered with a factory that created no parser.";

	private const string REENTRANT_MESSAGE = "The factory of a template engine asked for the parser that it was creating.";

	private readonly Dictionary<string, Engine> _engines = new(StringComparer.OrdinalIgnoreCase);

	private readonly ICliOutputParser? _fallback;

	private readonly Engine? _soleEngine;

	/// <summary>Initializes a new instance of the <see cref="TemplateEngineRouter"/> class.</summary>
	/// <param name="registrations">The registrations of the engines, in the order they were made.</param>
	/// <param name="provider">The service provider of the container, which the factories of the registrations receive.</param>
	/// <param name="fallback">The parser that answers a platform no engine of this router serves, or <see langword="null"/> for none.</param>
	/// <param name="keyed"><see langword="true"/> for the router of a keyed credential domain, which asks its fallback for
	/// a platform no registration lists; <see langword="false"/> for the router of the default domain, which sends such a
	/// platform to its engine when it holds exactly one registration.</param>
	/// <param name="claims">The platforms that the registrations claim with a template pack, or <see langword="null"/> when none does.</param>
	/// <exception cref="ArgumentNullException"><paramref name="registrations"/> or <paramref name="provider"/> is <see langword="null"/>.</exception>
	internal TemplateEngineRouter(IEnumerable<TemplateEngineRegistration> registrations, IServiceProvider provider, ICliOutputParser? fallback = null, bool keyed = false, TemplateEngineRegistration.Claims? claims = null)
	{
		ArgumentNullException.ThrowIfNull(registrations);
		ArgumentNullException.ThrowIfNull(provider);
		_fallback = fallback;

		// The platforms of the registrations whose present answer is an explicit claim: an explicit claim takes the platform from any earlier claim, a claim of own content only from another claim of own content.
		HashSet<string> taken = new(StringComparer.OrdinalIgnoreCase);

		List<Engine> engines = [];
		foreach (TemplateEngineRegistration registration in registrations)
		{
			Engine engine = new(registration, provider);
			engines.Add(engine);
			foreach (string platform in registration.Platforms)
			{
				bool isExplicit = claims is not null && claims.Holds(registration, platform);
				if (isExplicit || !taken.Contains(platform))
				{
					_engines[platform] = engine;
				}

				if (isExplicit)
				{
					_ = taken.Add(platform);
				}
			}
		}

		_soleEngine = !keyed && engines.Count == 1 ? engines[0] : null;
	}

	/// <inheritdoc/>
	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(rawOutput);

		if (_engines.TryGetValue(platform, out Engine? engine))
		{
			return engine.Parser.TryParse(platform, command, rawOutput, hostname, templateName, cancellationToken);
		}

		if (_soleEngine is not null)
		{
			return _soleEngine.Parser.TryParse(platform, command, rawOutput, hostname, templateName, cancellationToken);
		}

		return _fallback is null
			? new ParseOutcome(ParseStatus.TemplateNotFound, [])
			: _fallback.TryParse(platform, command, rawOutput, hostname, templateName, cancellationToken);
	}

	// The parser of one registration, created on first use. The router never disposes it: the parser of an engine is not required to be disposable, and what the container does with its engines at shutdown is not decided here.
	private sealed class Engine(TemplateEngineRegistration registration, IServiceProvider provider)
	{
		private readonly Lock _gate = new();

		private volatile ICliOutputParser? _parser;

		// True only while the factory runs, and only ever read under the lock, so only the thread that is inside the factory can see it: a call that finds it set is the factory asking for its own parser.
		private bool _creating;

		internal ICliOutputParser Parser
		{
			get
			{
				ICliOutputParser? parser = _parser;
				if (parser is not null)
				{
					return parser;
				}

				// The creation is under a lock so that it happens once also across threads, and a failure leaves nothing behind, so the next call tries again.
				lock (_gate)
				{
					parser = _parser;
					if (parser is null)
					{
						// The lock is re-entrant, so a factory that parses a platform of its own engine would come back here on the same thread and recurse without end.
						if (_creating)
						{
							throw new InvalidOperationException(REENTRANT_MESSAGE);
						}

						_creating = true;
						try
						{
							parser = registration.CreateParser(provider) ?? throw new InvalidOperationException(NO_PARSER_MESSAGE);
						}
						finally
						{
							_creating = false;
						}

						_parser = parser;
					}

					return parser;
				}
			}
		}
	}
}
