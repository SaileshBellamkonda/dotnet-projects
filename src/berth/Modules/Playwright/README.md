# GoldBull.Berth.Modules.Playwright

A throwaway Playwright server for browser tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the Playwright module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
PlaywrightContainer playwrightContainer = new PlaywrightBuilder("mcr.microsoft.com/playwright:v1.62.1@sha256:dcc5531e97840b9b5e794f2814476b21571c5124a3fca2267d73041f56e7580e").Build();

await playwrightContainer.StartAsync(cancellationToken);

IPlaywright playwright = await Playwright.CreateAsync();
IBrowser browser = await playwright.Chromium.ConnectAsync(playwrightContainer.GetConnectionString());
```

The image tag has to have the same major and minor version as the `Microsoft.Playwright` package of the test. The
browsers run in the container, so the test machine installs none. `GetNetwork` returns the network of the container, to
reach other containers from the browser.

The image is large, about 950 MB to download. When the container starts, it downloads the Playwright server package with
`npx` from the npm registry, so it needs network access. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. Playwright is published under the Apache License
2.0; the image also holds the Chromium, Firefox and WebKit browsers, Node.js and a Linux distribution, each under its
own licences. The Chromium of the image is Google Chrome for Testing, under Google's terms. The image also holds Google's
Widevine module, whose license allows no use of it without a separate agreement with Google.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
