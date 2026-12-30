# swibostyle-ssg

English | [日本語](README.ja.md)

A static site generator that renders pages with Razor components.

"SSG" has two meanings here: **Static Site Generator** and **Swibo Style(sheet-based) Generator**. The same project writes a web site and, typeset with style sheets, a book. "Swibo" (水母, suibo) is Japanese for jellyfish. The name and both meanings come from the predecessor of this project, [swibostyle-cli](https://github.com/swibostyle/swibostyle-cli).

The same rendering core is meant to run in two places:

- on regular .NET at build time, to generate every page as a static file
- as WebAssembly at the edge, to regenerate a single page on demand and to answer form submissions

**Status: early design stage. Build-time generation works, and one page and one form are served from the edge as a trial. Everything may change, including between the versions of the package.**

## Please reimplement rather than depend on this

This repository is an experimental implementation. It is not supported under any circumstances: there are no compatibility promises and no commitment to fix anything. The [package](#package) exists for the maintainer's own sites, and comes with the same lack of promises.

Instead of using it directly, you are encouraged to read it as a reference and write your own implementation.

If this project informed your work, it would be appreciated if you listed it among your own references, for example in a `REFERENCES.md` like [the one here](REFERENCES.md). This is a request, not a condition of the license.

## Use of AI

Most of the code and documentation in this repository is written by AI coding agents, directed and reviewed by the human maintainer.

- Commits written with an agent's help carry an `Assisted-by:` trailer naming the agent and model.
- Agents work under the rules in [AGENTS.md](AGENTS.md). In particular, other implementations are handled clean-room: the agent that reads another project's source does not write the corresponding code here.
- Review by the maintainer does not mean every line has been verified by hand. Treat the code accordingly.

## Building

Requires the .NET 10 SDK.

```sh
dotnet build  SwiboStyle.Ssg.slnx
dotnet test   SwiboStyle.Ssg.slnx
dotnet format SwiboStyle.Ssg.slnx --verify-no-changes
```

The rendering module of the documentation site is built by `dotnet publish site`, from a project that the build generates under `site/obj/`. It alone needs a preview .NET SDK, pinned by `src/SwiboStyle.Ssg/edge/global.json`, and the WASI SDK. `scripts/build-site.sh` installs both when they are missing.

| Directory | Contents |
| --- | --- |
| `src/SwiboStyle.Ssg/` | The rendering core |
| `src/SwiboStyle.Ssg.Cloudflare/` | What a site needs to be served by Cloudflare Workers: the redirect and header files, and the Worker scripts |
| `src/SwiboStyle.Ssg.Epub/` | Writes a site as an EPUB 3 book |
| `src/SwiboStyle.Ssg.TextImages/` | Draws emoji and similar characters of a book as images, with SkiaSharp |
| `samples/book/` | A sample book, written to an EPUB |
| `tests/` | Tests for the core |
| `docs/` | Documentation, written in Markdown (in Japanese) |
| `site/` | The documentation site, as one project: its pages and components, the `Program.cs` that describes it, and the entry of its Worker |

## Defining a site

A site is defined in one entry file: create a builder, register services, map the outputs, and generate.

```csharp
var builder = StaticSite.CreateBuilder();
builder.Services.AddSingleton(new NoteLibrary("content/notes"));

await using var site = builder.Build();
site.MapPages("/", "Pages/");
site.Map("/sitemap.xml", context => Sitemap.Create(context.Routes));
site.MapFiles("/", "public");

await site.GenerateAsync("dist");
```

- `MapPages` takes every component with a `@page` directive under `Pages/`. The path comes from the directive, and the build stops when a component is not where its route says: `Pages/Guide/GettingStarted.razor` has to be `@page "/guide/getting-started/"`.
- A component whose route has parameters, such as `@page "/notes/{slug}/"`, implements `IStaticPaths` to list the values. The last segment may be a catch-all parameter, such as `@page "/{*path}"`.
- `Map` writes what a function returns, as text or bytes. The function sees every route of the site, with the `[SiteMetadata]` of each page.
- `MapFiles` copies a directory. What it returns chooses among the files: `.Include("fonts/**")` and `.Exclude("**/*.md")` by pattern, `.IncludeIf("print")` and `.ExcludeIf("epub")` by `builder.Target`. Where two mappings copy one file to one place, the more specific decides, in either order: one that names its files with `Include`, then the one whose directory is further in. So `site.MapFiles("/", "Pages").Include("fonts/**").IncludeIf("print")`, or `site.MapFiles("/fonts/", "Pages/fonts").IncludeIf("print")`, beside a mapping of the whole of `Pages` keeps the fonts for the print edition. Two equally specific mappings of one file stop the build.
- `MapMarkdownPages<TLayout>("Pages")` makes a page of every Markdown file in a directory, drawn by a layout component that receives the document. A file may start with front matter (`---`); its `title` names the page, and the layout reads the other keys from `Document.Metadata`. `{.name}` after a heading or an image gives the element a class.
- `MapMarkdownPages<TLayout>("Pages", new MarkdownOptions { Ruby = true, DoubleBracketEmphasis = true })` also reads the ruby notation of Japanese novel sites (`｜base《reading》`, or `漢字《reading》`) and `《《text》》` as strong emphasis. Both are off by default.
- A file named `.md.razor` is Markdown that uses the components of the project, with nothing else written in it: front matter, Markdown, and `<Column Title="Note">…</Column>` where a column goes. `MapMarkdownPages<TLayout>("Pages", options, assembly)` makes pages of these too, with the same layout. The text inside the components is Markdown as well. `<MarkdownContent>` does the same for a part of an ordinary Razor page.
- A Markdown file may set its own path with `route: /guide/contents/` in its front matter, as `@page` does for a component, so that a file name such as `p-010-contents.md` does not show in the output. Links between Markdown files are still written to the source files and are rewritten to the routes. `displayOrder: 10` puts a document earlier in the list `MapMarkdownPages` returns.
- `new MarkdownOptions { HardLineBreaks = true }` keeps a line break inside a paragraph as a line break, as the manuscript of a novel expects.
- `EpubBook.TextImages = new SkiaTextImages(new() { EmojiFont = "…", TextFont = "…" })`, from the `SwiboStyle.Ssg.TextImages` package, shows the characters a reading system may not draw as images: emoji, and kana with a voiced mark that no single code point stands for (`あ゛`). The text stays in the `alt` of each image. The fonts are the book's own files.
- `SkiaTextImageOptions.Gaiji` names characters that are drawn with a font of their own, one image each: characters the body font lacks, or that reading systems cannot be trusted to have. The manuscript keeps the real character; `Readings` gives what is read aloud for it, and `SkiaTextImages.Characters` lets a check of characters pass what becomes an image.
- A project that makes more than one thing sets `builder.Target` (for example from the build configuration, `BuildConfiguration.Of()`, so that `dotnet run -c Print` makes the print edition). A page with `@attribute [IncludeIf("print")]` or `[ExcludeIf("print")]`, or a Markdown file with `includeIf: print` or `excludeIf: print` in its front matter, is mapped only for the targets it names. Two pages for different targets may have the same path (`Colophon.razor` and `ColophonPrint.razor` both at `/xhtml/colophon/`), so the reading order does not have to change with the target.
- `site.WriteEpubAsync("book.epub", new EpubBook { ... })`, from the `SwiboStyle.Ssg.Epub` package, writes the same outputs as an EPUB 3 book: pages become XHTML files, references are rewritten, and the package and navigation documents are made from the reading order. `samples/book/` is a book written this way. `Authors` takes plain names, or `new EpubCreator("…") { Role = "ill", FileAs = "…" }` to say what someone did and how the name is sorted; `TitleFileAs`, `Contributors` and `Series` say the rest a catalogue asks for. See [docs/design/book.md](docs/design/book.md) (in Japanese).
- `SourceLinter.CreateDefault().CheckMarkdown("Pages", options)`, from `SwiboStyle.Ssg.Lint`, looks at the Markdown sources before anything is written and reports what its rules find as `file(line,column): warning ID: message`: headings that skip a level, links to files that are not there, front matter keys nothing reads. A rule is a small class (`ISourceRule`), so a project adds its own, about structure or about prose; a source turns one off with `<!-- lint-disable-next-line ID -->`. See [docs/design/lint.md](docs/design/lint.md) (in Japanese).
- `SourceLinter.AddAccessibility()` adds the rules about accessibility (`SSGA…`): images that have no alternative text, a word whose characters each carry a ruby, emphasis dots written as a ruby, rubies that never use small kana, a word spread out with spaces, and link text such as "here". A finding names the standards it bears on after its message, such as `(WCAG 1.1.1; EPUB Accessibility 1.1)`; `SiteDiagnostic.References` holds them.
- Rules about characters, also in `SwiboStyle.Ssg.Lint`, find what cannot be seen by reading: radicals pasted where an ideograph was meant (`RadicalCharacters`), ligatures, soft hyphens and private use characters left by pasting (`PastedCharacters`), invisible characters (`InvisibleCharacters`), the wave dash and the fullwidth tilde in one file (`CharacterForms`), text that is not composed (`UnnormalizedText`), and characters outside a set (`AllowedCharacters`). A `CharacterSet` comes from a font (`SkiaCharacterSets.FromFont`, in the TextImages package), from a file with one code point on a line (`CharacterSet.FromFile`), or from ranges. A book adds the ones it wants; none is on by default.
- `EpubBook.Images = new SkiaBookImages(new() { Crops = [new("/image/cover.jpg", 116, 116)], MaxPixels = 4_000_000, MaxSide = 3200 })`, from the same package, changes the PNG and JPEG images of a book on their way in: it cuts the bleed off images drawn for print and scales images down to what stores accept, keeping the format. Images that need no change go in byte for byte. `IBookImages`, in `SwiboStyle.Ssg.Epub`, is the interface behind it.
- `EpubBook.Accessibility` writes the accessibility metadata that stores and libraries show to readers (`schema:accessMode`, `accessibilityFeature`, `accessibilityHazard` and the rest, and a conformance claim with who made it). The table of contents carries `role="doc-toc"`.
- `EpubBook.Rendition`, `EpubBook.Meta` and `EpubBook.Prefixes` add to the metadata of the package what a store or a reading system asks for: the layout of the whole book (`rendition:layout`), and any other statement, as a property (`EpubMeta.Property("ebpaj:guide-version", "1.1.3")`) or in the older `name`/`content` form (`EpubMeta.Named`). A prefix that is neither reserved nor declared stops the build.
- `EpubChecker.Check("book.epub")`, from the `SwiboStyle.Ssg.Epub` package, looks at a written EPUB without Java or any other tool: the `mimetype` entry, the container, what the package document has to say, files against the manifest, references and fragment identifiers in the pages, and manifest properties. It reports the same `SiteDiagnostic` values as the linter. It does not replace EPUBCheck.
- To run EPUBCheck itself, the checker stores use, inside the build and without a Java runtime, there is `SwiboStyle.Ssg.Extensions.EpubCheck`, in [swibostyle-ssg-extensions](https://github.com/swibostyle/swibostyle-ssg-extensions). It is kept apart because it brings in IKVM and software under other licenses.
- `BookPdf.WriteAsync("book-print.epub", "book-print.pdf")`, from the `SwiboStyle.Ssg.Epub` package, makes a PDF for printing: a browser on the machine (Chrome, Chromium or Edge) opens the written book in the [Vivliostyle](https://vivliostyle.org/) viewer and prints what it laid out. No Node.js and no npm are needed. The viewer, which is AGPL, does not ship with this library: one fixed version of it is fetched once from where its authors publish it and used only when its hash is the expected one. Page size, margins and page numbers come from the stylesheet of the book; `BookPdfOptions` adds crop marks and bleed. `BookPdfTools.Browser` names the browser when it is not in a usual place.
- The PDF gets an outline (bookmarks) of the headings of the book, which the browser writes from the pages it laid out; `Outline = false` leaves it out.
- `BookPdfPress.WriteAsync("book-print.pdf", "book-press.pdf")` makes the file a printer asks for, with [Ghostscript](https://www.ghostscript.com/) as a program of its own (AGPL; nothing of it ships with this library): PDF/X-1a, what is still RGB converted to CMYK (or everything to gray), fonts turned into outlines. Colours set with `BookPdfOptions.Colors` pass through unchanged. `BookPdfTools.Ghostscript` says how to run it when it is not `gs`, for example `["wsl", "gs"]`.
- The library reads no environment variables or settings files for these. Where the browser and Ghostscript are differs from machine to machine, so those choices are gathered in one type, `BookPdfTools`; the program of the book reads it from wherever it likes and passes the same value as `Tools` to both steps. The sample book binds it with `Microsoft.Extensions.Configuration` from `appsettings.json`, an uncommitted `appsettings.Local.json` and environment variables: `configuration.GetSection("Pdf").Get<BookPdfTools>()`.
- `BookPdfChecker.Check("book-print.pdf")` looks at the PDF for what a printer may refuse: Type 3 fonts (a browser writes them for glyphs it cannot embed as outlines) and fonts that are not embedded, each with the pages that use it. It only reads the file and needs no other tool.
- `BookPdfOptions.Colors` says what an RGB colour of the page is in print, and the PDF is rewritten accordingly: `["#000000"] = BookPdfColor.BlackOnly` keeps black text on the black plate, `BookPdfColor.Cmyk(…)` gives a fixed mix, `BookPdfColor.SpotInk("name", …)` a spot ink, and `["#010101"] = BookPdfColor.Registration` puts the crop marks (which the viewer draws in that colour) on every plate. The stylesheet stays RGB. With crop marks or bleed, the trim box and the bleed box of each page are written into the PDF. `BookPdfChecker.Check(pdf, rgb: true)` lists the RGB colours that are left.
- `return await SitePreview.RunAsync(args, async () => { /* build */ return "dist/book.epub"; });` gives the program a preview. `dotnet run -- serve` then serves what the build wrote (a directory, or the files inside an EPUB) at `http://localhost:5080/`, runs the build again inside the same process whenever a source file changes, and reloads the pages a browser has open. A build that fails is shown in the browser. `dotnet watch run -- serve` also follows changes to code. Without `serve` the build runs once, as before. See [docs/design/preview.md](docs/design/preview.md) (in Japanese).
- Two outputs with the same path stop the build, whatever their kinds.

The reasons are in [docs/design/site-builder.md](docs/design/site-builder.md) (in Japanese).

## Serving from Cloudflare Workers

Nothing in the core knows where a site is served. What only Cloudflare Workers reads is in a second package, `SwiboStyle.Ssg.Cloudflare`.

```csharp
site.MapCloudflareRedirects([new("/old/", "/new/")]);
site.MapCloudflareHeaders([new("/images/*", "Cache-Control", "public, max-age=86400")]);
```

- Both files are checked before they are written, because the platform silently skips a line it cannot read.
- Building a project that references the package copies the scripts of a Worker that renders pages on demand to `swibo-ssg-worker/` in the build output. The MSBuild property `SwiboSsgWorkerScriptsDirectory` chooses another directory. The Worker script of a site that writes its own entry imports `on-demand.js` from there.
- The WebAssembly module that such a Worker loads is built by each site. A site described with `SsgApp` in one `Program.cs` gets it from `dotnet publish`: the package generates the project of the module next to the build output and builds it with the preview SDK. `site/` is an example, and [docs/design/single-project.md](docs/design/single-project.md) (in Japanese) has the reasons.
- A handler can be a class: `[Route("/contact/")]` on it, the method names of Razor Pages (`OnGet`, `OnPostAsync`), and `site.OnDemand.MapHandler<ContactHandler>()`. `form.Bind<ContactInput>()` reads a form into a type and validates it with the attributes of `System.ComponentModel.DataAnnotations` on its properties.
- For such a site, the build also writes the entry script of the Worker (`worker/index.js`) and copies the scripts next to it, so the site writes no JavaScript. `SwiboSsgWriteWorkerEntry=false` turns that off.
- The components of a page rendered on request can inject `HostCalls` and await it in `OnParametersSetAsync` or `OnInitializedAsync`, to get their data from the host before the page is rendered.
- The same Worker accepts the forms a site declares with `OnDemandRouter.MapPost`. The handler is C# in the module, written like a handler of ASP.NET Core's minimal APIs; it awaits requests that the Worker sends on its behalf and names secrets without reading them. The reasons are in [docs/design/forms.md](docs/design/forms.md) (in Japanese).
- A page can wait for its host before it is rendered (`MapGet`): its handler awaits a query on a D1 database, a request, a Workers AI model or a write to an R2 bucket, all named by their bindings. `MapPost` handlers that take a `JsonBody` accept JSON, `HostCalls.MatchesAsync` lets the Worker compare the bearer token of a request with a secret, and `MapTask` declares work that a handler starts with `StartTaskAsync` and that runs after the response was sent.
- `CloudflareWorkerRoutes.Write` writes the route manifest the Worker reads and stops the build when `assets.run_worker_first` of the Wrangler file lists other paths than the routes of the site.

The reasons are in [docs/design/hosting.md](docs/design/hosting.md) (in Japanese).

## Package

Four NuGet packages are published on GitHub Packages, at `https://nuget.pkg.github.com/swibostyle/index.json`: `SwiboStyle.Ssg`, the rendering core, `SwiboStyle.Ssg.Cloudflare`, `SwiboStyle.Ssg.Epub`, and `SwiboStyle.Ssg.TextImages`. They share one version. GitHub Packages asks for a token even to read a public package. Without a token, the same files are attached to each [release](https://github.com/swibostyle/swibostyle-ssg/releases) from 0.13.1 on: download them into a folder and name that folder as a package source.

A version is published by pushing a tag named `v` followed by the `Version` in `src/Directory.Build.props`, such as `v0.10.0`. Versions below 1.0 may break compatibility at any time.

## The documentation site

The site at <https://swibostyle-ssg.kyoki-railway.co.jp/> is `docs/` generated by this project itself.

```sh
bash scripts/build-site.sh                                            # generate site/dist and the edge module
node scripts/check-edge-output.mjs                                    # check that both hosts render the same bytes
node scripts/check-forms.mjs                                          # check form handling, on both hosts
npx wrangler deploy --config site/wrangler.jsonc                      # publish (maintainer only)
```

`scripts/build-site.sh` does the generation step and first installs the .NET SDKs and the WASI SDK that the machine lacks. It is the build command for hosted builds, whose machines do not ship .NET.

## Contributing

Issues are welcome, but a response is not guaranteed. Code pull requests are not accepted.
See [CONTRIBUTING.md](CONTRIBUTING.md) for the details and the reasons.

## Documents

| File | Purpose |
| --- | --- |
| [AGENTS.md](AGENTS.md) | Working rules for coding agents and humans (in Japanese) |
| [CONTRIBUTING.md](CONTRIBUTING.md) | How issues and outside code are handled |
| [REFERENCES.md](REFERENCES.md) | Specifications and other projects consulted during design |
| [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) | Licenses of code and packages that ship with this project |
| [SECURITY.md](SECURITY.md) | How to report a vulnerability |

## License

[MIT](LICENSE)
