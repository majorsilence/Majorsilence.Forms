# Majorsilence.Forms.WinFormsShims.Compat.Skia

The SkiaSharp surface of [Majorsilence.Forms.WinFormsShims.Compat](https://www.nuget.org/packages/Majorsilence.Forms.WinFormsShims.Compat):
[Majorsilence.Forms.Skia](https://www.nuget.org/packages/Majorsilence.Forms.Skia) generated at build time against
the `System.Windows.Forms`-namespace build.

```
dotnet add package Majorsilence.Forms.WinFormsShims.Compat.Skia
```

It holds `SKControl` and `SKGLControl`, `SkiaGraphics`, `Graphics.FromCanvas` and the SkiaSharp overloads of
`Graphics`. Use it instead of `Majorsilence.Forms.Skia`, never beside it.

How it is generated: `tools/CompatSync` in the [repository](https://github.com/majorsilence/Majorsilence.Forms).
