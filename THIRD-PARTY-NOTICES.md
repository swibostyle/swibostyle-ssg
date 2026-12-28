# Third-party notices

This file lists code and packages that ship as part of this project, with their licenses.

Material that was only consulted during design, and is not included in the project, belongs in [REFERENCES.md](REFERENCES.md) instead.

## Shipped with the library

| Component | Version | License | Used for |
| --- | --- | --- | --- |
| [Markdig](https://github.com/xoofx/markdig) | 1.6.0 | BSD-2-Clause | Converting Markdown to HTML |
| [Microsoft.AspNetCore.Components.Web](https://github.com/dotnet/aspnetcore) | 10.0.16 | MIT | Rendering Razor components to HTML |
| [Microsoft.Extensions.DependencyInjection](https://github.com/dotnet/runtime) | 10.0.16 | MIT | Providing services to components |

The `SwiboStyle.Ssg.TextImages` package depends on these as well.

| Component | Version | License | Used for |
| --- | --- | --- | --- |
| [SkiaSharp](https://github.com/mono/SkiaSharp) (`SkiaSharp`, `SkiaSharp.HarfBuzz`, `SkiaSharp.NativeAssets.Linux.NoDependencies`), with [Skia](https://skia.org/) inside its native library | 4.159.0 | MIT (Skia: BSD-3-Clause) | Drawing characters as images |
| [HarfBuzzSharp](https://github.com/mono/SkiaSharp) (`HarfBuzzSharp`, `HarfBuzzSharp.NativeAssets.Linux`), with [HarfBuzz](https://github.com/harfbuzz/harfbuzz) inside its native library | 15.0.0.100 | MIT (HarfBuzz: MIT, the "Old MIT" text) | Joining the code points of an emoji into one glyph |

The `SwiboStyle.Ssg.EpubCheck` package depends on these as well. Only the IKVM packages are NuGet dependencies. EPUBCheck and the libraries it uses are not inside the package: a project that references it downloads them from Maven Central when it builds, and IKVM turns them into assemblies of that project's output.

| Component | Version | License | Used for |
| --- | --- | --- | --- |
| [IKVM](https://github.com/ikvmnet/ikvm) (`IKVM` and the packages it brings), with the class library of OpenJDK 8 inside | 8.16.3 | MIT (the class library: GPL-2.0 with the Classpath exception) | Running Java code inside .NET |
| [IKVM.Maven.Sdk](https://github.com/ikvmnet/ikvm-maven) | 1.12.2 | MIT | Resolving EPUBCheck and its dependencies from Maven Central when a project builds |
| [EPUBCheck](https://github.com/w3c/epubcheck) (`org.w3c:epubcheck`) | 5.4.0 | BSD-3-Clause | Checking a book |
| The libraries EPUBCheck depends on, about forty, as its `pom.xml` names them. Among them [Saxon-HE](https://www.saxonica.com/) 11.4 (MPL-2.0), [ICU4J](https://icu.unicode.org/) 77.1 (Unicode License), [Jing](https://github.com/relaxng/jing-trang) (BSD-3-Clause), Xerces, Guava, Jackson, Apache Commons and Apache HttpComponents (Apache-2.0) and the TwelveMonkeys image readers (BSD-3-Clause) | as EPUBCheck 5.4.0 pins them | Each its own; the `licenses` folder of an EPUBCheck release has the texts | Schemas, stylesheets, Unicode data and image formats inside EPUBCheck |

The ranges in `src/SwiboStyle.Ssg.TextImages/EmojiData.cs` are made from `emoji-data.txt` of the Unicode Character Database 18.0.0, © Unicode, Inc., under the [Unicode License v3](https://www.unicode.org/license.txt).

## Used only to build and test

| Component | Version | License | Used for |
| --- | --- | --- | --- |
| [Microsoft.Extensions.Configuration](https://github.com/dotnet/runtime) (`Microsoft.Extensions.Configuration.Json`, `Microsoft.Extensions.Configuration.EnvironmentVariables`, `Microsoft.Extensions.Configuration.Binder`) | 10.0.16 | MIT | Reading the settings of a machine in the sample book; no shipped package references them |
| [Microsoft.NET.Test.Sdk](https://github.com/microsoft/vstest) | 18.13.0 | MIT | Running tests |
| [xunit](https://github.com/xunit/xunit) | 2.9.3 | Apache-2.0 | Writing tests |
| [xunit.runner.visualstudio](https://github.com/xunit/visualstudio.xunit) | 4.0.2 | Apache-2.0 | Running tests |

The tests also use two small subsets of fonts, in `tests/SwiboStyle.Ssg.Tests/Fonts/`, which are not part of any package.

| Component | License | Used for |
| --- | --- | --- |
| A subset of [BIZ UDMincho](https://github.com/googlefonts/morisawa-biz-ud-mincho), © 2022 The BIZ UDMincho Project Authors | OFL-1.1 | Testing how kana with a voiced mark are drawn |
| A subset of [Noto Color Emoji](https://github.com/googlefonts/noto-emoji), © Google Inc. | OFL-1.1 | Testing how emoji are drawn |

## Linked into the edge module

The WebAssembly module of the edge host is a build output and is not stored in this repository. Building it links these in.

| Component | Version | License | Used for |
| --- | --- | --- | --- |
| [.NET runtime for Native AOT](https://github.com/dotnet/runtime) (`Microsoft.DotNet.ILCompiler`, `Microsoft.NETCore.App.Runtime.NativeAOT.wasi-wasm`) | 12.0.0-alpha.1.26610.110 | MIT | Compiling the rendering core to WebAssembly, and the runtime inside the module |
| [wasi-libc](https://github.com/WebAssembly/wasi-libc), from [WASI SDK](https://github.com/WebAssembly/wasi-sdk) | WASI SDK 34 | Apache-2.0 WITH LLVM-exception, Apache-2.0 or MIT; parts under MIT, BSD and CC0 | The C library the runtime is linked against |
