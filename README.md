# DotnetProjectKit

Shared project metadata, identity, runtime target, and asset resolution for .NET packaging tools.

## Deployment

Publish with DotnetDeployer:

```bash
dotnetdeployer --config deployer.yaml --release-version 1.0.0
```

## Project metadata

For multi-target projects, use `new ApplicationInfoResolver("net10.0")` to
evaluate MSBuild properties for the same target framework used to publish.
The parameterless resolver keeps the project's default evaluation. The XML
fallback cannot evaluate MSBuild conditions.

`ApplicationInfo.AppStreamScreenshots` exposes the optional
`AppStreamScreenshots` property as a semicolon-separated string of screenshot
URLs in display order. Consumers decide how to validate and present the URLs.
