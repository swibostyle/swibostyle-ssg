# swibostyle-ssg

[English](README.md) | 日本語

Razor コンポーネントでページを描画する、静的サイトジェネレータです。

「SSG」には、二つの意味があります。**Static Site Generator**（静的サイトジェネレータ）と、**Swibo Style(sheet-based) Generator**（スタイルシートで組む、すいぼ式の生成器）です。同じプロジェクトから、ウェブサイトも、スタイルシートで組んだ本も書き出します。「Swibo」は水母（すいぼ）、クラゲのことです。名前も、この二つの意味も、前身の [swibostyle-cli](https://github.com/swibostyle/swibostyle-cli) から受け継いでいます。

同じ描画の中核を、二つの場所で動かすことを目指しています。

- ビルド時に、通常の .NET の上で。すべてのページを静的なファイルとして生成します。
- エッジで、WebAssembly として。求められた 1 ページだけを生成し直し、フォームの送信に答えます。

**状態：設計の初期段階です。ビルド時の生成は動いていて、エッジでは、ページとフォームをひとつずつ試しています。パッケージの版の間も含めて、すべてが変わる可能性があります。**

## 依存するより、再実装をお勧めします

このリポジトリは実験的な実装です。いかなる場合もサポートの対象外です。互換性の約束も、修正の約束もありません。[パッケージ](#パッケージ)はメンテナ自身のサイトのためのもので、同じく何も約束しません。

直接使うのではなく、参考として読み、ご自身で新たに実装することをお勧めします。

このプロジェクトが参考になった場合は、ご自身の参考文献（たとえば[ここにあるもの](REFERENCES.md)のような `REFERENCES.md`）に記載していただけるとうれしいです。これはお願いであって、ライセンスの条件ではありません。

## AI の利用について

このリポジトリのコードと文書の大半は、AI のコーディングエージェントが書いています。人のメンテナが指示とレビューを行っています。

- エージェントが手伝ったコミットには、エージェントとモデルの名前を記した `Assisted-by:` が末尾に付きます。
- エージェントは [AGENTS.md](AGENTS.md) の作法に従います。特に、他の実装はクリーンルーム方式で扱います。他のプロジェクトのソースを読んだエージェントは、対応する部分のコードをここに書きません。
- メンテナがレビューしていることは、すべての行を人の手で検証したという意味ではありません。そのつもりで扱ってください。

## ビルド

.NET 10 SDK が必要です。

```sh
dotnet build  SwiboStyle.Ssg.slnx
dotnet test   SwiboStyle.Ssg.slnx
dotnet format SwiboStyle.Ssg.slnx --verify-no-changes
```

文書のサイトの描画用のモジュールは、`dotnet publish site` が作ります。プロジェクトは、ビルドが `site/obj/` の中に作ります。ここだけが、プレビュー版の .NET SDK（`src/SwiboStyle.Ssg/edge/global.json` で固定）と WASI SDK を必要とします。どちらも、無ければ `scripts/build-site.sh` が入れます。

| ディレクトリ | 内容 |
| --- | --- |
| `src/SwiboStyle.Ssg/` | 描画の中核 |
| `src/SwiboStyle.Ssg.Cloudflare/` | Cloudflare Workers に載せるためのもの。転送とヘッダーのファイルの書き出しと、Worker のスクリプト |
| `src/SwiboStyle.Ssg.Epub/` | サイトを EPUB 3 の本として書き出すもの |
| `src/SwiboStyle.Ssg.TextImages/` | 本の中の絵文字などを、SkiaSharp で画像にするもの |
| `samples/book/` | 見本の本。EPUB に書き出す |
| `tests/` | 中核のテスト |
| `docs/` | 文書（Markdown） |
| `site/` | 文書のサイト。1 つのプロジェクトで、ページと部品、サイトを記述する `Program.cs`、Worker の入口を持つ |

## サイトの定義

サイトは、入口のファイルひとつで定義します。ビルダーを作り、サービスを登録し、出力を結び付け、書き出します。

```csharp
var builder = StaticSite.CreateBuilder();
builder.Services.AddSingleton(new NoteLibrary("content/notes"));

await using var site = builder.Build();
site.MapPages("/", "Pages/");
site.Map("/sitemap.xml", context => Sitemap.Create(context.Routes));
site.MapFiles("/", "public");

await site.GenerateAsync("dist");
```

- `MapPages` は、`Pages/` 以下にある、`@page` を持つコンポーネントをすべてページにします。パスは `@page` に書いたものです。置き場所とルートが合わないコンポーネントがあれば、ビルドを止めます。`Pages/Guide/GettingStarted.razor` は `@page "/guide/getting-started/"` でなければなりません。
- ルートに変数があるコンポーネント（`@page "/notes/{slug}/"`）は、`IStaticPaths` を実装して、値の一覧を返します。最後の区切りには、残りをすべて受ける変数（`@page "/{*path}"`）を置けます。
- `Map` は、関数が返した文字列かバイト列を書き出します。関数は、サイトのすべてのルートを、各ページの `[SiteMetadata]` とともに読めます。
- `MapFiles` は、ディレクトリを写します。返ってきたものに続けて、写すファイルを選べます。`.Include("fonts/**")`・`.Exclude("**/*.md")` はパターンで、`.IncludeIf("print")`・`.ExcludeIf("epub")` は `builder.Target` で選びます。同じファイルを同じ場所へ写す割り当てが二つあれば、具体的なほうが決めます（書いた順は関係ありません）。`Include` で名指ししたものが先で、次に、元のディレクトリが深いものです。`Pages` 全体を写すのと並べて `site.MapFiles("/", "Pages").Include("fonts/**").IncludeIf("print")`、または `site.MapFiles("/fonts/", "Pages/fonts").IncludeIf("print")` と書けば、フォントは印刷用にだけ入ります。同じ具体さの割り当てがぶつかると、ビルドが止まります。
- `MapMarkdownPages<TLayout>("Pages")` は、ディレクトリの中の Markdown を 1 つずつページにする。描くのは、文書を受け取るレイアウトのコンポーネント。ファイルの先頭にメタデータの欄（`---`）を書ける。`title` がページの題名になり、ほかのキーはレイアウトが `Document.Metadata` から読む。見出しや画像の後ろの `{.名前}` は、その要素のクラスになる。
- `MapMarkdownPages<TLayout>("Pages", new MarkdownOptions { Ruby = true, DoubleBracketEmphasis = true })` と書くと、小説の投稿サイトのルビの記法（`｜親文字《よみ》`、`漢字《よみ》`）と、`《《文字》》` の強調も読む。どちらも既定では読まない。
- `.md.razor` という名前のファイルは、プロジェクトの部品を使える Markdown になる。ほかに書くものは無く、メタデータの欄と Markdown を書き、コラムを置きたい所に `<Column Title="豆知識">…</Column>` と書く。`MapMarkdownPages<TLayout>("Pages", options, assembly)` は、これも同じレイアウトでページにする。部品の中の文字も Markdown として読む。Razor のページの一部だけを Markdown にしたいときは、`<MarkdownContent>` で囲む。
- Markdown のファイルは、フロントマターの `route: /guide/contents/` で自分のパスを決められます。コンポーネントの `@page` と同じ役目で、`p-010-contents.md` のようなファイル名を出力に出さずに済みます。Markdown どうしのリンクは、これまでどおりソースのファイルに向けて書けば、`route` に書き換わります。`displayOrder: 10` と書くと、`MapMarkdownPages` が返す並びで前に来ます。
- `new MarkdownOptions { HardLineBreaks = true }` と書くと、段落の中の改行を、改行のまま出す。小説の原稿のための設定。
- `SwiboStyle.Ssg.TextImages` パッケージの `EpubBook.TextImages = new SkiaTextImages(new() { EmojiFont = "…", TextFont = "…" })` は、読む側が描けないことのある文字を画像にする。絵文字と、1 つの符号位置を持たない、濁点の付いたかな（`あ゛`）が対象。元の文字は、画像の `alt` に残る。フォントは、本が自分で用意したファイルを指す。
- `SkiaTextImageOptions.Gaiji` には、専用のフォントで 1 文字ずつ画像にする文字（外字）を渡す。本文のフォントに無い字や、読む側の環境にあると当てにできない字。原稿には本物の文字を書いたままでよい。`Readings` は読み上げ用の代替テキスト、`SkiaTextImages.Characters` は、画像になる文字を原稿の文字の検査で通すための集合。
- ひとつのプロジェクトから複数のものを作るときは、`builder.Target` に向き先の名前を入れる（たとえばビルド構成から。`BuildConfiguration.Of()` で読めるので、`dotnet run -c Print` で印刷版を作れる）。`@attribute [IncludeIf("print")]`・`[ExcludeIf("print")]` を付けたページと、メタデータの欄に `includeIf: print`・`excludeIf: print` と書いた Markdown は、名指しした向き先のときだけページになる。向き先の違う 2 つのページは同じパスを名乗れる（`Colophon.razor` と `ColophonPrint.razor` がどちらも `/xhtml/colophon/`）ので、読む順番を向き先ごとに書き分けずに済む。
- `SwiboStyle.Ssg.Epub` パッケージの `site.WriteEpubAsync("book.epub", new EpubBook { ... })` は、同じ出力を EPUB 3 の本として書き出す。ページは XHTML のファイルになり、参照は書き換えられ、パッケージ文書と目次は読む順番から作られる。`samples/book/` が、この形で書いた本の見本。 `Authors` には名前だけを並べても、`new EpubCreator("…") { Role = "ill", FileAs = "…" }` と書いて役割と並べるときの読みを言っても良い。題名の読み（`TitleFileAs`）、手伝った人（`Contributors`）、シリーズ（`Series`）も言える。詳しくは [docs/design/book.md](docs/design/book.md)。
- `SwiboStyle.Ssg.Lint` の `SourceLinter.CreateDefault().CheckMarkdown("Pages", options)` は、書き出す前に Markdown の原稿を見て、ルールが見つけたものを `ファイル(行,桁): warning 識別子: 文` の形で返す。段を飛ばした見出し、無いファイルへのリンク、誰も読まないメタデータのキーなど。ルールは小さなクラス（`ISourceRule`）なので、構成についても文章についても、プロジェクトが自分のものを足せる。原稿の側では `<!-- lint-disable-next-line 識別子 -->` で止められる。詳しくは [docs/design/lint.md](docs/design/lint.md)。
- `SourceLinter.AddAccessibility()` は、アクセシビリティのルール（`SSGA…`）を足す。代替テキストの無い画像、1 文字ずつルビを振った語、ルビで書いた傍点、小書きのかなを使わないルビ、空白で字間を空けた語、「こちら」のようなリンクの文言。見つけたものは、文の後ろに関わる基準を添える（`(WCAG 1.1.1; EPUB Accessibility 1.1)` など）。`SiteDiagnostic.References` が持つ。
- 同じ `SwiboStyle.Ssg.Lint` に、読んでも分からない文字の誤りを見るルールがある。漢字のつもりで貼り付けられた部首（`RadicalCharacters`）、貼り付けで残る合字・ソフトハイフン・私用領域の文字（`PastedCharacters`）、見えない文字（`InvisibleCharacters`）、ひとつのファイルに混ざった波ダッシュと全角チルダ（`CharacterForms`）、合成されていない文字（`UnnormalizedText`）、集合の外の文字（`AllowedCharacters`）。文字の集合（`CharacterSet`）は、フォントから（TextImages のパッケージの `SkiaCharacterSets.FromFont`）、1 行にひとつ符号を書いたファイルから（`CharacterSet.FromFile`）、または範囲から作る。はじめからは入っていない。本が、要るものを足す。
- 同じパッケージの `EpubBook.Images = new SkiaBookImages(new() { Crops = [new("/image/cover.jpg", 116, 116)], MaxPixels = 4_000_000, MaxSide = 3200 })` は、本に入る PNG と JPEG を加工する。印刷用に描いた画像の塗り足しを切り落とし、書店が受け付ける大きさに縮める。形式は変えない。加工の要らない画像は、元のバイト列のまま入る。差し込み口は `SwiboStyle.Ssg.Epub` の `IBookImages`。
- `EpubBook.Accessibility` は、書店や図書館が読者に見せるアクセシビリティのメタデータ（`schema:accessMode`・`accessibilityFeature`・`accessibilityHazard` など、適合の主張と、誰がそう判断したか）を書く。目次には `role="doc-toc"` が付く。
- `EpubBook.Rendition`・`EpubBook.Meta`・`EpubBook.Prefixes` は、書店や読む側の環境が求める項目を、パッケージ文書のメタデータに足す。本全体の組み方（`rendition:layout`）と、任意の項目（`EpubMeta.Property("ebpaj:guide-version", "1.1.3")`、古い `name`・`content` の形は `EpubMeta.Named`）。予約も宣言もされていない接頭辞は、ビルドを止める。
- `SwiboStyle.Ssg.Epub` パッケージの `EpubChecker.Check("book.epub")` は、書き出した EPUB を、Java などの外の道具なしで確かめる。`mimetype`、コンテナー、パッケージ文書に必要なもの、ファイルとマニフェストの食い違い、ページの中の参照と `#` の先、マニフェストの properties を見る。返すのは、リンターと同じ `SiteDiagnostic`。EPUBCheck の代わりではない。
- 書店が使う検査の道具 EPUBCheck そのものを、ビルドの中で、Java なしで動かすには、[swibostyle-ssg-extensions](https://github.com/swibostyle/swibostyle-ssg-extensions) の `SwiboStyle.Ssg.Extensions.EpubCheck` を使う。IKVM と、別のライセンスのソフトウェアを連れてくるので、別のリポジトリに分けてある。
- `SwiboStyle.Ssg.Epub` パッケージの `BookPdf.WriteAsync("book-print.epub", "book-print.pdf")` は、印刷用の PDF を作る。機械にあるブラウザー（Chrome・Chromium・Edge）が、書き出した本を [Vivliostyle](https://vivliostyle.org/) のビューアーで開き、組んだものを印刷する。Node.js も npm も要らない。AGPL のビューアーは、このライブラリに含まれない。決まったひとつの版を公開元から一度だけ取り、ハッシュが合うときだけ使う。判型・余白・ノンブルは本のスタイルシートに従う。トンボと塗り足しは `BookPdfOptions` で指定する。ブラウザーがよくある場所に無いときは、`BookPdfTools.Browser` で指す。
- PDF には、本の見出しのしおりが付く。ブラウザーが、組んだページの見出しから書く。要らないときは `Outline = false` にする。
- `BookPdfPress.WriteAsync("book-print.pdf", "book-press.pdf")` は、印刷所が求めるファイルを作る。[Ghostscript](https://www.ghostscript.com/) を別のプログラムとして呼ぶ（AGPL。このライブラリには含まれない）。PDF/X-1a にし、残っている RGB を CMYK に（または全体をグレーに）変換し、フォントを輪郭にする。`BookPdfOptions.Colors` で決めた色は、そのまま通る。`gs` で動かせないときは、`BookPdfTools.Ghostscript` に動かし方を渡す（たとえば `["wsl", "gs"]`）。
- ライブラリは、これらのために環境変数も設定ファイルも読まない。ブラウザーや Ghostscript の場所は機械ごとに違うので、その項目は `BookPdfTools` ひとつにまとめてある。本のプログラムが好きな所から読み、同じ値を両方の `Tools` に渡す。見本の本は、`Microsoft.Extensions.Configuration` で `appsettings.json`、コミットしない `appsettings.Local.json`、環境変数から束ねて読む（`configuration.GetSection("Pdf").Get<BookPdfTools>()`）。
- `BookPdfChecker.Check("book-print.pdf")` は、印刷所が受け取らないことがあるものを PDF から探す。Type 3 のフォント（ブラウザーが、輪郭のまま埋め込めない字に使う）と、埋め込まれていないフォントを、使っているページつきで知らせる。ファイルを読むだけで、外の道具は要らない。
- `BookPdfOptions.Colors` で、ページの RGB の色が印刷では何の色かを決め、PDF をそのとおりに書き換える。`["#000000"] = BookPdfColor.BlackOnly` は黒い文字を墨の版だけにし、`BookPdfColor.Cmyk(…)` は決まった掛け合わせ、`BookPdfColor.SpotInk("名前", …)` は特色、`["#010101"] = BookPdfColor.Registration` はトンボ（ビューアーがその色で描く）を全部の版に出す。スタイルシートは RGB のまま。トンボや塗り足しを付けたときは、各ページの仕上がり枠と裁ち落とし枠も PDF に書く。残っている RGB の色は `BookPdfChecker.Check(pdf, rgb: true)` が挙げる。
- `return await SitePreview.RunAsync(args, async () => { /* ビルド */ return "dist/book.epub"; });` と書くと、プログラムがプレビューを持ちます。`dotnet run -- serve` で、ビルドが書き出したもの（ディレクトリ、または EPUB の中のファイル）を `http://localhost:5080/` で配り、ソースが変わるたびに同じプロセスの中でビルドをやり直し、ブラウザーで開いているページを読み込み直します。失敗したビルドは、ブラウザーに表示します。`dotnet watch run -- serve` なら、コードの変更にも追従します。`serve` が無ければ、これまでどおりビルドを 1 回動かします。詳しくは [docs/design/preview.md](docs/design/preview.md)。
- 同じパスの出力が二つあれば、種類が違っていても、ビルドを止めます。

理由は [docs/design/site-builder.md](docs/design/site-builder.md) にあります。

## Cloudflare Workers で配る

中核は、サイトがどこで配られるかを知りません。Cloudflare Workers だけが読むものは、2 つ目のパッケージ `SwiboStyle.Ssg.Cloudflare` にあります。

```csharp
site.MapCloudflareRedirects([new("/old/", "/new/")]);
site.MapCloudflareHeaders([new("/images/*", "Cache-Control", "public, max-age=86400")]);
```

- どちらのファイルも、書き出す前に検査します。読めない行を、基盤が黙って読み飛ばすためです。
- パッケージを参照したプロジェクトをビルドすると、求められたときに描画する Worker のスクリプトが、ビルドの成果物の `swibo-ssg-worker/` に複写されます。MSBuild のプロパティ `SwiboSsgWorkerScriptsDirectory` で、別のディレクトリにできます。入口を自分で書くサイトの Worker のスクリプトは、そこから `on-demand.js` を読み込みます。
- その Worker が読み込む WebAssembly のモジュールは、サイトごとに作ります。`SsgApp` を使って 1 つの `Program.cs` で記述したサイトでは、`dotnet publish` が作ります。パッケージが、モジュールのプロジェクトをビルドの成果物の側に作り、プレビュー版の SDK でビルドします。`site/` がその例で、理由は [docs/design/single-project.md](docs/design/single-project.md) に書いています。
- 処理は、クラスにも書けます。クラスに `[Route("/contact/")]` を付け、メソッドの名前は Razor Pages と同じ（`OnGet`・`OnPostAsync`）にして、`site.OnDemand.MapHandler<ContactHandler>()` で登録します。`form.Bind<ContactInput>()` は、フォームを型に読み込み、プロパティに付けた `System.ComponentModel.DataAnnotations` の属性で検証します。
- こうしたサイトでは、Worker の入口のスクリプト（`worker/index.js`）もビルドが書き、スクリプトを隣に複写します。サイトは JavaScript を書きません。`SwiboSsgWriteWorkerEntry=false` で止められます。
- 求められたときに描くページのコンポーネントは、`HostCalls` を注入し、`OnParametersSetAsync` や `OnInitializedAsync` で `await` して、描く前にホストからデータを得られます。
- 同じ Worker が、サイトが `OnDemandRouter.MapPost` で宣言したフォームを受け付けます。答えを決めるのは、モジュールの中の C# で、ASP.NET Core の Minimal API と同じ書き方をします。外への送信は Worker に頼んで `await` し、秘密は名前で指すだけで、値を読みません。理由は [docs/design/forms.md](docs/design/forms.md) に書いています。
- ページは、描く前にホストを待てます（`MapGet`）。関数は、D1 のデータベースへの問い合わせ、外への要求、Workers AI のモデル、R2 への書き込みを、バインディングの名前で指して `await` します。`JsonBody` を引数に取る `MapPost` の関数は JSON を受け、`HostCalls.MatchesAsync` は要求のトークンと秘密の見比べを Worker に頼みます。`MapTask` で宣言した仕事は、関数が `StartTaskAsync` で始め、応答の後で動きます。
- `CloudflareWorkerRoutes.Write` は、Worker が読むルートの一覧を書き、Wrangler のファイルの `assets.run_worker_first` がサイトのルートと食い違えば、ビルドを止めます。

理由は [docs/design/hosting.md](docs/design/hosting.md) に書いています。

## パッケージ

NuGet パッケージを 4 つ、GitHub Packages（`https://nuget.pkg.github.com/swibostyle/index.json`）で配っています。描画の中核の `SwiboStyle.Ssg` と、`SwiboStyle.Ssg.Cloudflare`、`SwiboStyle.Ssg.Epub`、`SwiboStyle.Ssg.TextImages` です。版は共通です。GitHub Packages は、公開のパッケージを読むときにもトークンを求めます。 トークンが無いときは、0.13.1 以降の各[リリース](https://github.com/swibostyle/swibostyle-ssg/releases)に同じファイルが付いています。フォルダーに置いて、そのフォルダーをパッケージの取得元に指定してください。

`v` に `src/Directory.Build.props` の `Version` を続けた名前のタグ（例：`v0.10.0`）を push すると、その版が公開されます。1.0 より前の版は、いつでも互換性を壊すことがあります。

## 文書のサイト

<https://swibostyle-ssg.kyoki-railway.co.jp/> は、`docs/` をこのプロジェクト自身で生成したものです。

```sh
bash scripts/build-site.sh                                            # site/dist とエッジ用のモジュールを生成
node scripts/check-edge-output.mjs                                    # 二つのホストが同じバイト列を描画することを検査
node scripts/check-forms.mjs                                          # フォームの受け付けを、二つのホストで検査
npx wrangler deploy --config site/wrangler.jsonc                      # 公開（メンテナのみ）
```

`scripts/build-site.sh` は生成の手順を実行します。マシンに無い .NET SDK と WASI SDK は、先に入れます。.NET を持たないホスト側のビルド環境では、これをビルドコマンドにします。

## コントリビュート

issue は歓迎しますが、対応はお約束しません。コードのプルリクエストは受け付けていません。
詳しい内容と理由は [CONTRIBUTING.md](CONTRIBUTING.md)（英語）をご覧ください。

## 文書

| ファイル | 役割 |
| --- | --- |
| [AGENTS.md](AGENTS.md) | コーディングエージェントと人のための作法 |
| [CONTRIBUTING.md](CONTRIBUTING.md) | issue と外部のコードの扱い（英語） |
| [REFERENCES.md](REFERENCES.md) | 設計で参照した仕様と他のプロジェクト（英語） |
| [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) | 同梱するコードとパッケージのライセンス（英語） |
| [SECURITY.md](SECURITY.md) | 脆弱性の報告のしかた（英語） |

## ライセンス

[MIT](LICENSE)
