# Majorsilence.Forms.WinFormsShims.Compat.Avalonia

The desktop backend for [Majorsilence.Forms.WinFormsShims.Compat](https://www.nuget.org/packages/Majorsilence.Forms.WinFormsShims.Compat):
[Majorsilence.Forms.Avalonia](https://www.nuget.org/packages/Majorsilence.Forms.Avalonia) generated at build
time against the `System.Windows.Forms`-namespace build, so `Application.Run (new Form1 ())` opens a native
window on Windows, macOS and Linux.

```
dotnet add package Majorsilence.Forms.WinFormsShims.Compat
dotnet add package Majorsilence.Forms.WinFormsShims.Compat.Avalonia
```

Referencing it is enough: the forms assembly finds the backend by name at startup.

- Desktop only (`net8.0`, `net10.0`). The browser, Android and iOS rows of the original backend, and the Uno,
  GTK, WPF and headless backends, have no compat build yet.
- Use it instead of `Majorsilence.Forms.Avalonia`, never beside it.

How it is generated: `tools/CompatSync` in the [repository](https://github.com/majorsilence/Majorsilence.Forms).
