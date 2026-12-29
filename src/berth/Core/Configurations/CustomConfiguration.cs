// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations;

internal abstract class CustomConfiguration(IReadOnlyDictionary<string, string?> properties)
{
	private readonly IReadOnlyDictionary<string, string?> _properties = properties;

	protected virtual Version? GetDockerApiVersion(string propertyName) => _properties.TryGetValue(propertyName, out string? propertyValue) && !string.IsNullOrEmpty(propertyValue) && Version.TryParse(propertyValue, out Version? dockerApiVersion) ? dockerApiVersion : null;

	protected virtual string? GetDockerConfig(string propertyName) => GetPropertyValue<string>(propertyName);

	protected virtual Uri? GetDockerHost(string propertyName) => _properties.TryGetValue(propertyName, out string? propertyValue) && !string.IsNullOrEmpty(propertyValue) && Uri.TryCreate(propertyValue, UriKind.RelativeOrAbsolute, out Uri? dockerHost) ? dockerHost : null;

	protected virtual string? GetDockerContext(string propertyName) => GetPropertyValue<string>(propertyName);

	protected virtual string? GetDockerHostOverride(string propertyName) => GetPropertyValue<string>(propertyName);

	protected virtual string? GetDockerSocketOverride(string propertyName) => GetPropertyValue<string>(propertyName);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A value that is not JSON configures no registry credentials.")]
	protected virtual JsonDocument? GetDockerAuthConfig(string propertyName)
	{
		_ = _properties.TryGetValue(propertyName, out string? propertyValue);

		if (string.IsNullOrEmpty(propertyValue))
		{
			return null;
		}

		try
		{
			return JsonDocument.Parse(propertyValue);
		}
		catch (Exception)
		{
			return null;
		}
	}

	protected virtual string? GetDockerCertPath(string propertyName) => GetPropertyValue<string>(propertyName);

	protected virtual bool GetDockerTls(string propertyName) => GetPropertyValue<bool>(propertyName);

	protected virtual bool GetDockerTlsVerify(string propertyName) => GetPropertyValue<bool>(propertyName);

	protected virtual bool GetCleanupDisabled(string propertyName) => GetPropertyValue<bool>(propertyName);

	protected virtual string? GetHubImageNamePrefix(string propertyName) => GetPropertyValue<string>(propertyName);

	protected virtual ushort? GetWaitStrategyRetries(string propertyName) => GetPropertyValue<ushort?>(propertyName);

	protected virtual TimeSpan? GetWaitStrategyInterval(string propertyName) => GetPropertyValue<TimeSpan?>(propertyName);

	protected virtual TimeSpan? GetWaitStrategyTimeout(string propertyName) => GetPropertyValue<TimeSpan?>(propertyName);

	protected virtual TimeSpan? GetNamedPipeConnectionTimeout(string propertyName) => GetPropertyValue<TimeSpan?>(propertyName);

	private T? GetPropertyValue<T>(string propertyName)
	{
		Type type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);

		bool isNullable = type != typeof(T);

		bool hasValue = _properties.TryGetValue(propertyName, out string? propertyValue);

		if (typeof(TimeSpan) == type)
		{
			return (T?)(object?)(hasValue && TimeSpan.TryParse(propertyValue, CultureInfo.InvariantCulture, out TimeSpan result) && result > TimeSpan.Zero ? result : null);
		}

		switch (Type.GetTypeCode(type))
		{
			case TypeCode.Boolean:
				{
					return (T?)(object?)(hasValue && bool.TryParse(propertyValue, out bool result) ? result : isNullable ? null : "1".Equals(propertyValue, StringComparison.Ordinal));
				}

			case TypeCode.UInt16:
				{
					return (T?)(object?)(hasValue && ushort.TryParse(propertyValue, out ushort result) ? result : isNullable ? null : 0);
				}

			case TypeCode.String:
				{
					return (T?)(object?)(string.IsNullOrEmpty(propertyValue) ? null : propertyValue);
				}

			default:
				throw new ArgumentOutOfRangeException(typeof(T).Name);
		}
	}
}
