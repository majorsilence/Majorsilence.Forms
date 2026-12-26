# Majorsilence.Forms.Avalonia.NativeStatic

Publishes a Majorsilence.Forms Avalonia app with NativeAOT and with SkiaSharp, HarfBuzzSharp, ANGLE (Windows) and
libAvaloniaNative (macOS) linked into the executable, so none of those libraries is published beside it.

```xml
<PropertyGroup>
  <PublishAot>true</PublishAot>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="Majorsilence.Forms.Avalonia.NativeStatic" Version="..." />
</ItemGroup>
```

```bash
dotnet publish -c Release -r linux-x64   # or linux-arm64, win-x64, win-arm64, osx-x64, osx-arm64
```

Without `PublishAot` the package changes nothing.

## Before you publish

- **Linux** still loads fontconfig and FreeType from the system. Linking needs `libfontconfig1-dev` and
  `libfreetype-dev`, and the libraries are built on Ubuntu 24.04, which sets the oldest glibc the app can run on.
- **Trimming** removes members only reached by reflection. Root what you bind, including `DataGridView.DataSource` and
  `PropertyGrid.SelectedObject` types; see
  [Binding and trimming](https://github.com/majorsilence/Majorsilence.Forms/blob/main/docs/backends.md#binding-and-trimming).
- **Versions** of SkiaSharp and Avalonia must be the ones the libraries were built from. The build fails otherwise.

## Licenses

Linking these libraries means your application has to carry their notices, and publishing does not copy them beside your
executable. Each `Majorsilence.NativeStatic.*` package has a `THIRD-PARTY-NOTICES.txt` at its root, under
`~/.nuget/packages/<package id>/<version>/`.

- Your documentation must say "This software is based in part on the work of the Independent JPEG Group."
- The SkiaSharp packages include Adobe's DNG SDK. Its license makes whoever distributes it in a commercial product agree
  to defend and indemnify Adobe against claims arising from that distribution.

This is a summary and not legal advice. The license texts are what apply.
