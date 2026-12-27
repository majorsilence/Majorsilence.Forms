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

- **Linux** still loads fontconfig and FreeType from the system; see [Linux packages](#linux-packages). The libraries
  are built on Ubuntu 24.04, which sets the oldest glibc the app can run on.
- **Trimming** removes members only reached by reflection. Root what you bind, including `DataGridView.DataSource` and
  `PropertyGrid.SelectedObject` types; see
  [Binding and trimming](https://github.com/majorsilence/Majorsilence.Forms/blob/main/docs/backends.md#binding-and-trimming).
- **Versions** of SkiaSharp and Avalonia must be the ones the libraries were built from. The build fails otherwise.

## Linux packages

On the machine that publishes the app (Ubuntu and Debian names):

```bash
sudo apt install clang zlib1g-dev libfontconfig1-dev libfreetype-dev
```

`clang` and `zlib1g-dev` are what any NativeAOT publish needs. The other two are for linking these libraries; without
them the publish fails with `cannot find -lfontconfig` and `cannot find -lfreetype`.

People who run the app do not need any of those, only the runtime libraries, which a desktop install normally has
already. A slim container or a minimal server may not:

```bash
sudo apt install libfontconfig1 libfreetype6
```

## Licenses

Linking these libraries means your application has to carry their notices, and publishing does not copy them beside your
executable. Each `Majorsilence.NativeStatic.*` package has a `THIRD-PARTY-NOTICES.txt` at its root, under
`~/.nuget/packages/<package id>/<version>/`.

- Your documentation must say "This software is based in part on the work of the Independent JPEG Group."

This is a summary and not legal advice. The license texts are what apply.
