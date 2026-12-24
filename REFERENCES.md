# References

Specifications, documentation, and other projects consulted while designing this project.

Nothing listed here is included in the repository. Components that ship with the project are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## How entries are recorded

Each entry states what it is, where it was read (with the commit or date), its license, and what was learned from it.
For other implementations, only the design side reads the source. See the clean-room rules in [AGENTS.md](AGENTS.md).

## Specifications and official documentation

Anyone working on this project may read these.

| Source | Read on | What was learned |
| --- | --- | --- |
| [Render Razor components outside of ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/blazor/components/render-components-outside-of-aspnetcore) (Microsoft Learn) | 2026-12-14 | Razor components can be rendered to an HTML string without an ASP.NET Core host. |
| [Cloudflare Workers: limits](https://developers.cloudflare.com/workers/platform/limits/) | 2026-12-14 | Size, startup time, memory, and CPU limits that the edge host must fit in. |
| [Cloudflare Workers: static assets routing](https://developers.cloudflare.com/workers/static-assets/routing/single-page-application/) | 2026-12-14 | The order in which a request is matched against static files and the Worker script. |
| [dotnet/runtime#134781](https://github.com/dotnet/runtime/pull/134781) | 2026-12-14 | Native AOT for WebAssembly targets is being built in the main .NET runtime. |
| [WASI 0.2.12 WIT definitions](https://github.com/WebAssembly/WASI/tree/v0.2.12/proposals) (`cli`, `clocks`, `filesystem`, `io`, `random`) | 2026-12-14 | The signatures of the WASI functions that the edge module imports, to implement them in the host script. |
| [Component Model: Canonical ABI](https://github.com/WebAssembly/component-model/blob/main/design/mvp/CanonicalABI.md) | 2026-12-14 | How WIT results, options, records and lists are laid out in linear memory when a core module imports those functions. |
| [wasi-libc license](https://github.com/WebAssembly/wasi-libc/blob/main/LICENSE) | 2026-12-14 | The licenses of the C library that is linked into the edge module. |
| [Compiling with Native AOT](https://github.com/dotnet/runtime/blob/main/src/coreclr/nativeaot/docs/compiling.md) (dotnet/runtime) | 2026-12-14 | Which package feed serves daily builds of the Native AOT compiler. |
| Build targets shipped in the `Microsoft.DotNet.ILCompiler` package and the .NET SDK, version `12.0.0-alpha.1.26610.110` | 2026-12-14 | The MSBuild properties and items that drive linking for WASI: the runtime-pack route for the target, the library flavor of the runtime, exported entry points, extra linker and compiler arguments. |
| `clang --help` and `wasm-component-ld --help` of WASI SDK 34 | 2026-12-14 | The switch that selects the reactor execution model, and the switch that skips wrapping the linked module into a component. |
| [Runtime configuration options for garbage collection](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector) (Microsoft Learn) | 2026-12-14 | Which heap settings are documented, and that they can be set from the project file. The documented region settings had no effect on this target; see the design record. |
| [Cloudflare Workers: Wasm in JavaScript](https://developers.cloudflare.com/workers/runtime-apis/webassembly/javascript/) | 2026-12-14 | A Worker imports a `.wasm` file as a compiled module and should instantiate it at the top level of the script. |
| [Cloudflare Workers: static assets and the Worker script](https://developers.cloudflare.com/workers/static-assets/routing/worker-script/) | 2026-12-14 | A request that matches a static file is served without running the script; the script handles the rest. `run_worker_first` lists the paths that reach the script before static files, and a missing-file navigation is otherwise answered without the script. |
| [Cloudflare Workers: static assets binding](https://developers.cloudflare.com/workers/static-assets/binding/) | 2026-12-14 | Fetching through the assets binding applies the configured handling of missing files, which serves the 404 page. |
| [Cloudflare Workers: HTML handling](https://developers.cloudflare.com/workers/static-assets/routing/advanced/html-handling/) | 2026-12-14 | How static assets redirect between paths with and without a trailing slash, so that on-demand pages behave the same. |
| [Cloudflare Workers: Cache API](https://developers.cloudflare.com/workers/runtime-apis/cache/) | 2026-12-14 | Which response headers decide how long an entry is stored, and that only GET requests can be cache keys. |
| [Cloudflare Workers: redirects](https://developers.cloudflare.com/workers/static-assets/redirects/) and [headers](https://developers.cloudflare.com/workers/static-assets/headers/) | 2026-12-16 | The line formats of the `_redirects` and `_headers` files, the status codes a redirect may have, and the limits on line length and on the number of entries, to check them before writing the files. |
| [Cloudflare D1: Workers Binding API](https://developers.cloudflare.com/d1/worker-api/) | 2026-12-16 | How a Worker prepares a statement, binds its values and runs several statements as one batch, for the host call that queries a database. |
| [Cloudflare Workers AI: bindings](https://developers.cloudflare.com/workers-ai/configuration/bindings/) | 2026-12-16 | How a Worker runs a model through its binding, for the host call that runs a model. |
| [Cloudflare R2: Workers API reference](https://developers.cloudflare.com/r2/api/workers/workers-api-reference/) | 2026-12-16 | How a Worker writes an object with its content type, for the host call that stores an object. |
| [Cloudflare Workers: context (`waitUntil`)](https://developers.cloudflare.com/workers/runtime-apis/context/) | 2026-12-16 | That work handed to `waitUntil` continues after the response was sent, and for how long, for tasks. |
| [Wrangler: bundling](https://developers.cloudflare.com/workers/wrangler/bundling/) and [configuration](https://developers.cloudflare.com/workers/wrangler/configuration/) | 2026-12-14 | How non-JavaScript files become modules of the Worker, and how a rule changes the type a file is imported as. |
| [System.ComponentModel.DataAnnotations](https://learn.microsoft.com/en-us/dotnet/api/system.componentmodel.dataannotations) (Microsoft Learn: `ValidationAttribute`, `Validator`) | 2026-12-17 | Which members of a validation attribute judge a value without a validation context, and that the validator and the context look up members through reflection that trimming may remove. |
| [Razor Pages: handler methods](https://learn.microsoft.com/en-us/aspnet/core/razor-pages/?view=aspnetcore-10.0) (Microsoft Learn) | 2026-12-17 | The names by which a page model's methods are found (`OnGet`, `OnPost`, with an optional `Async` suffix), to name the methods of a handler class the same way. |
| [ASP.NET Core Blazor routing](https://learn.microsoft.com/en-us/aspnet/core/blazor/fundamentals/routing?view=aspnetcore-10.0) (Microsoft Learn) | 2026-12-16 | The router finds routable components only by the attribute that `@page` produces; a component may declare several routes; a catch-all parameter comes last and captures the remaining segments as one string; parameter names are matched without regard to case. |
| The manuscript of a book written for swibostyle-cli (not public; no link) | 2026-12-18 | Which front matter keys and which Markdown extensions a real manuscript relies on: per-page order, classes, navigation flags and page-side hints in the front matter; classes in braces after headings and images; raw HTML wrappers with Markdown inside. Nothing of its text is reproduced here. |
| [The notation help of Kakuyomu](https://kakuyomu.jp/help/entry/notation) (the help page only; no code) | 2026-12-18 | The rules of the ruby and emphasis notation: the bar may be full-width or half-width, without a bar the base is the run of kanji before the brackets, a bar before `《` shows the bracket, the base is at most 20 characters and the reading at most 50, and neither spans a line break. |
| [Unicode Technical Standard #51, Unicode Emoji](https://www.unicode.org/reports/tr51/) and `emoji-data.txt` of the Unicode Character Database | 2026-12-18 (version 18.0.0) | Which code points are shown as emoji by default, which need a variation selector, and how modifiers, joiners, flags, keycaps and tags make one emoji out of several code points. |
| [SkiaSharp API documentation](https://learn.microsoft.com/dotnet/api/skiasharp) | 2026-12-18 | How to load a font from a file, shape text with HarfBuzz, read the outline of a glyph, and encode a PNG. |
| [EPUB 3.3](https://www.w3.org/TR/epub-33/) (W3C Recommendation; the sections on the OCF ZIP container, the container file, the package document and its manifest) | 2026-12-20 | What a checker of a written book has to look at: the `mimetype` entry comes first, is not compressed, has no extra field and holds exactly the media type; files under `META-INF`, `mimetype` and the package document are not listed in the manifest; which metadata is required and how `dcterms:modified` is written; exactly one item is the navigation document; `svg`, `mathml` and `scripted` are declared whenever a page matches them. |
| `vivliostyle build --help` of Vivliostyle CLI 11.6.1, and the `license` field of the `@vivliostyle/cli`, `@vivliostyle/core` and `@vivliostyle/viewer` packages (no source read) | 2026-12-24 | The arguments of the command that makes a PDF from an EPUB file (output, size, crop marks, bleed, the browser to drive), and that all three packages are AGPL-3.0, which is why the CLI is run as a program of its own and nothing of it is shipped. |

## Other implementations

Only the design side may read the source of these.

| Project | Read at | License | What was learned |
| --- | --- | --- | --- |
| [SharpFlare](https://github.com/sebastienros/SharpFlare) | commit `243e8bf`, 2026-12-14 | MIT | That a Native AOT WebAssembly module built as a WASI reactor can run inside a Worker, which build properties that takes, and which WASI imports the .NET runtime asks for at startup. |
| [swibostyle-cli](https://github.com/swibostyle/swibostyle-cli) (`README.md`, `docs/SSG.md`, the headings of the other documents and the sample project under `tests/fixtures`; no source of the tool) | commit `2d57e72`, 2026-12-16 | MIT (its PDF server: AGPL, not read) | Which outputs of a generator are not pages, and that a function producing such an output needs to see the list of all routes. How the project of a book is laid out, as a model for laying out a site as one project. |
| [ASP.NET Core](https://github.com/dotnet/aspnetcore) (`RendererSynchronizationContext.cs` only), a dependency of this project | tag `v10.0.0`, 2026-12-16 | MIT | When the synchronization context of the renderer runs a continuation in place and when it posts it to the thread pool, to decide where the rendering module hands a host call result to a waiting component. Nothing of it is reimplemented here. |
| [press-ready](https://github.com/vibranthq/press-ready) (the package metadata, the file list and the Ghostscript arguments in `lib/`, as installed with Vivliostyle CLI 11.6.1) | version 4.0.3, 2026-12-24 | Apache-2.0 (its bundled ICC profile: its own terms, not read) | That the tool is a thin wrapper that runs Ghostscript's `pdfwrite` device (PDF/X, CMYK or gray conversion, fonts turned into outlines) and reads the font list from `pdffonts`; about 400 lines. Nothing of it is in this repository. |
