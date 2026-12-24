# 本の書き出し（EPUB）

サイトと同じ形のプロジェクトから、電子書籍（EPUB 3）を書き出す。`SwiboStyle.Ssg.Epub` が受け持つ。

## ねらい

- 本のプロジェクトを、サイトのプロジェクトと同じ見た目にする。ページは `Pages/` に Markdown と Razor で置き、
  部品は `Components/` に置き、`Program.cs` が組み立てる。
- 本に固有の決まり（XML として読まれること、1 ページが 1 ファイルであること、目録が要ること）は、書き出すときに吸収する。
  原稿とレイアウトは、ウェブのページと同じ書き方のままにする。
- 読む側の環境が受け付けないものは、黙って通さず、ビルドを止める。本は配った後に直せない。

## プロジェクトの形

```
Book/
├── Components/        レイアウトと、コラムなどの部品
├── Pages/
│   ├── xhtml/         本文。chapter-1.md、Column.md.razor（部品を使う Markdown）、Colophon.razor
│   ├── style/         スタイルシート
│   └── image/         画像
└── Program.cs
```

```csharp
await using var site = StaticSite.CreateBuilder().Build();
var chapters = site.MapMarkdownPages<ChapterPage>("Pages", options, typeof(Book).Assembly);
site.MapPages("/", "Pages/", typeof(Book).Assembly);
site.MapFiles("/", "Pages", file => !file.EndsWith(".md") && !file.EndsWith(".razor"));

await site.WriteEpubAsync("dist/book.epub", new EpubBook
{
    Title = "…", Identifier = "urn:uuid:…", Language = "ja",
    PageProgression = EpubPageProgression.RightToLeft,
    Spine = [new("/xhtml/cover/", "表紙") { Landmark = "cover" }, .. EpubSpineItem.FromDocuments(chapters)],
});
```

本は、サイトの出力の別の書き出し方である。`GenerateAsync` がディレクトリに書くものを、`WriteEpubAsync` は 1 つの EPUB にまとめる。
本のための別の組み立て方を作らなかったのは、ページ・生成する出力・ファイルの写しという 3 つの出力の種類が、本でもそのまま要るからである。
見本は `samples/book/` にある。見本は、組み立てと書き出しを `SitePreview.RunAsync` に関数として渡していて、`dotnet run -- serve` で[書きながら確かめられる](preview.md)。

求められたときの描画（`SsgApp`）は使わない。本には配信のときに動くものが無いので、静的なサイトの入口（`StaticSite`）だけで足りる。

## 書き出すときに変えること

### 1 ページを 1 ファイルにする

サイトはページをディレクトリで配る（`/xhtml/chapter-1/` は `xhtml/chapter-1/index.html`）。本は 1 ページが 1 ファイルなので、
`xhtml/chapter-1.xhtml` に置く。ページの中の参照（`href`・`src`・`poster`・`xlink:href`）は、サイトのパスとして解決してから、
本の中のファイルへの相対パスに書き換える。

- 原稿とレイアウトは、ウェブと同じく `/style/book.css` や `chapter-2.md` と書けばよい。
- 行き先が本の中に無い参照は、ビルドを止める。外への参照（`https:` など）とページ内の参照（`#…`）は、そのまま残す。
- スタイルシートの中の `url(...)` は書き換えない。スタイルシートからの相対パスで書く。

### XML として読める形にする

EPUB の本文は XHTML で、XML として読まれる。描画の結果は HTML なので、次のように扱う。

- 描画の部品は、中身の無い要素を `<br>`、値の無い属性を `hidden` と書く。ソースに `<br />` と書いても変わらない。
  この 2 つだけは、書き出すときに閉じる（`<br />`、`hidden=""`）。
- それ以外は、XML として読めることを求める。読めなければ、ファイルと行を示して止める。
  HTML を寛容に読む部品は入れなかった。依存が増えるうえ、閉じ忘れを黙って直すと、意図と違う入れ子のまま本になる。
- 要素は XHTML の名前空間に入れる。`svg` と `math` の中は、それぞれの名前空間に入れる。
- `epub:type` は、名前空間の宣言を書かなくても使える。`&nbsp;` など、よく使う名前つきの文字参照も読める。
- 原稿に残る `markdown="1"` は取り除く。
- 中身の無い要素（`<div></div>`）は、開始と終了のタグを分けて書く。古い読み取り側が `<div />` を閉じていないものと読むことがあるため。

### 目録と目次を作る

- パッケージ文書（`package.opf`）は、本の記述（`EpubBook`）と、書き出したファイルから作る。
  ファイルの種類は拡張子から決め、本が持てない種類のファイルがあれば止める。
  ページが SVG・MathML・スクリプトを含むときは、その印（`properties`）を付ける。
- 読む順番（`Spine`）は、`Program.cs` が並べる。並べなかったページは、その後ろに、登録の順で続く。
- 目次（`nav.xhtml`）は、読む順番のうち、目次に載せると印を付けたページから作る。本の節目（表紙・本文の始まり）も、ここから作る。
- Markdown のメタデータから読む順番を作る関数（`EpubSpineItem.FromDocuments`）は、前身の道具の原稿が使っていたキー
  （`displayOrder`・`isNavigationItem`・`isGuideItem`・`epubType`・`epubPageProperty`）を読む。原稿を書き直さずに移せるようにするため。
  本に固有のキーの意味を決めているのは、この関数だけである。並び順（`displayOrder`）とパス（`route`、前身の `outputFileName`）は、
  サイトでも要るので、中核が読む（[Markdown のディレクトリ](markdown-tree.md)）。
- 更新日時（`Modified`）を与えると、同じ入力から同じバイト列の EPUB ができる。ZIP の中の日時にも同じ値を使う。

中身は、既定で `item/` の下に置く。`mimetype` は、決まりのとおり、先頭に、圧縮せずに置く。

## 描けない文字を画像にする

読む側の環境は、すべての文字を描けるわけではない。絵文字は、端末によって欠けたり、白黒になったりする。
かなに濁点を付けた「あ゛」のように、1 つの符号位置を持たない組は、濁点が離れて表示される。
流通する本では、こうした文字を画像にして、元の文字は代替テキスト（`alt`）に残す。

```csharp
using var images = new SkiaTextImages(new()
{
    EmojiFont = "fonts/NotoColorEmoji.ttf",
    TextFont = "fonts/BIZUDMincho-Regular.ttf",
});
await site.WriteEpubAsync("dist/book.epub", new EpubBook { /* … */ TextImages = images });
```

仕組みは 2 つに分けた。

- **差し込み口**（`SwiboStyle.Ssg.Epub` の `ITextImages`）。文字のどの部分を画像にするか（`Find`）と、その画像（`Draw`）を答えるもの。
  EPUB の書き出しは、ページの文字をたどって、答えの部分を `<img class="…" src="…" alt="元の文字">` に替え、画像を本に足す。
  同じ文字の並びは 1 度だけ描き、ファイル名は符号位置の 16 進（`image/text/1f600.png`）なので、何度作っても同じ名前になる。
  `title`・`script`・`style` の中と、SVG・MathML の中の文字は替えない。目次（題名から作る）も替えない。
- **描くもの**（`SwiboStyle.Ssg.TextImages` の `SkiaTextImages`）。SkiaSharp でフォントから PNG を描く。
  別のパッケージにしたのは、SkiaSharp が OS ごとのネイティブの部品を持つからである。画像にしない本は、これを参照しなくて済む。

何を画像にするか。

| 対象 | 決め方 | 描き方 |
| --- | --- | --- |
| 絵文字 | Unicode の絵文字のデータ（`emoji-data.txt`）による。絵文字として表示される文字と、絵文字の異体字セレクター（U+FE0F）が付いた文字。肌の色、ZWJ でつないだ並び、国旗、キーキャップ、タグの並びは、まとめて 1 つ | 絵文字のフォントで形を整えて（HarfBuzz）描き、描かれた範囲で正方形に切り出す |
| 濁点・半濁点の付いたかな・漢字 | かな・漢字の直後に、結合文字（U+3099・U+309A）か、単独の濁点・半濁点（`゛`・`゜`）がある組のうち、合成済みの文字が無いもの | 本文のフォントで、文字の仮想ボディ（1em 四方）に描く |

- `★` や `♪`、異体字セレクターの無い `☺` は、文字のままにする。地の文の記号を、黙って絵に替えないためである。
- 「か゛」のように合成済みの文字（が）がある組は、替えない。
- 濁点の位置は、そのフォントが「が」「ぱ」で濁点を置いている位置（描かれた範囲の右上の角）に合わせる。フォントごとの調整の値を持たずに済む。
- 単独の濁点（`゛`）を前の文字に載せるのは、原稿ではこちらで打たれることが多いからである。`SpacingVoicedMarks = false` でやめられる。
- フォントに字形が無いときは、ビルドを止める。欠けた画像の入った本を、気付かずに出さないためである。
- 既定では 1em を 128 ピクセルで描く。`Grayscale = true` で、色の無い印刷のために濃淡だけで描く。
- 画像の大きさと位置は、本のスタイルシートが決める（`img.emoji`・`img.voiced-kana` に `width: 1em; height: 1em;` など）。
  かなの画像は、下の辺からベースラインまでが 0.12em である。
- フォントは同梱しない。本が、使うフォントのファイルを指す。

見つける範囲を、正規化しても 1 文字にならない並びの全体にしなかったのは、結合文字をフォントが正しく置ける文字体系まで
画像にしてしまうからである。日本語の本で実際に困る、かな・漢字と濁点の組に限った。

## 向き先による出し分け

電子書籍と印刷では、表紙や奥付が違い、スタイルシートも違う。原稿のほとんどは同じなので、ひとつのプロジェクトから両方を作る。

```csharp
var builder = StaticSite.CreateBuilder();
builder.Target = BuildConfiguration.Of() == "Print" ? "print" : "epub";
await using var site = builder.Build();
```

- 向き先（`Target`）は、ただの名前である。何という名前の向き先があるかは、本が決める。
- ページは、自分がどの向き先のものかを言える。Markdown はメタデータの欄の `includeIf`・`excludeIf`（名前か、名前の並び）、
  コンポーネントは `@attribute [IncludeIf("print")]`・`[ExcludeIf("print")]`。言わないページは、どの向き先にも入る。
- `includeIf` を書いたページは、向き先を決めていないサイトには入らない。「この向き先のときだけ」と書いたものを、黙って入れないためである。
- 名前は、大文字と小文字を区別せずに比べる。ビルド構成の名前（`Print`）をそのまま向き先にしてもよい。
- 外したページは、マップされない。どこからもリンクされていないページが、本に紛れ込むことが無い。
- 向き先ごとに中身の違うページは、別のファイルに書いて、同じパスを名乗らせる。Markdown は `route`、コンポーネントは `@page` に同じパスを書く。
  外すかどうかを先に決め、パスはその後で比べるので、重ならない。読む順番やリンクは、向き先を気にせず、そのパスを書けばよい。

向き先をビルド構成から選ぶのは、`dotnet run -c Print` という、.NET の利用者が既に知っている切り替え方に乗るためである。
.NET SDK は、ビルド構成の名前をアセンブリに書き込むので（`AssemblyConfigurationAttribute`）、`BuildConfiguration.Of()` はそれを読むだけで、
ビルドの仕組みを足していない。プロジェクトには、構成の名前を `<Configurations>Debug;Release;Print</Configurations>` と並べておく。
スタイルシートの切り替えは、本の `Program.cs` とレイアウトが、同じ名前を見て決める。見本の本は、`-c Print` で奥付とスタイルシートが変わる。奥付は 2 つのファイルが同じパスを名乗っていて、読む順番は 1 通りである。

印刷版も EPUB として書き出す。組版の道具には、EPUB を読んで PDF にするものがあるので、PDF のための別の書き出し方は作っていない。PDF にするところは「印刷用の PDF」に書く。

## 確かめ方

テストは、ZIP の並び、パッケージ文書と目次の中身、参照の書き換え、止めるべき入力を見る。
規格への適合は EPUBCheck で確かめる。見本の本は、EPUBCheck 5.3.0 でエラーも警告も無い。
EPUBCheck は Java の道具なので、パッケージにも CI にも入れていない。手元で、書き出した EPUB に対して走らせる。

## 書誌（誰が何をしたか、どう並べるか）

書店や本棚のアプリは、本を著者の名前や題名の読みで並べ、同じシリーズの巻を束ねる。そのための情報は、
パッケージ文書のメタデータに書く。`EpubBook` で言えるのは次のもの。

| 言うこと | 書き方 | パッケージ文書 |
| --- | --- | --- |
| 作った人 | `Authors = ["架空 太郎"]`（名前だけ） | `dc:creator` |
| 役割と読み | `new("架空 太郎") { Role = "aut", FileAs = "カクウ タロウ" }` | `role`（`marc:relators`）と `file-as` |
| 手伝った人 | `Contributors = [new("架空 花子") { Role = "bkd" }]` | `dc:contributor` |
| 題名の読み | `TitleFileAs = "サンプル ノ ホン"` | 題名の `file-as` |
| 出版者の読み | `PublisherFileAs` | 出版者の `file-as` |
| シリーズと巻 | `Series = new("架空叢書") { Position = 2 }` | `belongs-to-collection`・`collection-type`・`group-position` |

- 名前だけの書き方は、そのまま残した。文字列は `EpubCreator` に変わるので、これまでの `Authors = ["…"]` は直さなくて良い。
  役割も読みも言わない人には、識別子も付かない（出力は 0.11 までと同じ）。
- 役割は MARC の関係子コード（小文字 3 文字。`aut` 著者、`ill` イラスト、`edt` 編集、`trl` 翻訳、`bkd` 装丁など）で書く。
  コードの一覧は持たず、形だけを確かめる。一覧は増えるので、抱えると古くなる。形が違えば、書き出す前に止める。
- 読み（`file-as`）は、並べるための文字列で、画面に出る名前ではない。かなで書くか、ローマ字で書くかは、
  届け先の書店の決まりに従う。ここでは決めない。
- 役割や読みは、EPUB 3 の `refines` で、要素を指して書く。EPUB 2 の `opf:role`・`opf:file-as` 属性は書かない。
- 巻の番号は小数も書ける（`2.5`）。シリーズはひとつ。

## 書き出した本を確かめる（EpubChecker）

`EpubChecker.Check("dist/book.epub")` は、書き出した `.epub` を開いて、書店に届く前に見つけたい誤りを探す。
見つけたものは、原稿のリンターと同じ型（`SiteDiagnostic`）で返る（[原稿を確かめる](lint.md)）。

```csharp
if (EpubChecker.Check(epubFile).Write())
{
    throw new InvalidOperationException("The book that was written has errors; they are listed above.");
}
```

| 識別子 | 見るもの | 重さ |
| --- | --- | --- |
| `SSG201` | アーカイブが読めること。`mimetype` が先頭にあり、圧縮されておらず、追加の欄を持たず、中身がちょうど `application/epub+zip` であること | 誤り |
| `SSG202` | `META-INF/container.xml` があり、指しているパッケージ文書があること | 誤り |
| `SSG203` | パッケージ文書に、識別子・題名・言語・更新日時（1 つだけ、決まった書式）・マニフェスト・スパインがあること | 誤り |
| `SSG204` | スパインが指す項目が、マニフェストにあること | 誤り |
| `SSG205` | マニフェストの項目のファイルが、本の中にあること。同じファイルを 2 度挙げていないこと | 誤り |
| `SSG206` | 本の中のファイルが、マニフェストに挙がっていること（`mimetype`・`META-INF/`・パッケージ文書は除く） | 注意 |
| `SSG207` | ページの中の参照（`href`・`src` など）の先のファイルと、`#` の先の識別子があること | 誤り |
| `SSG208` | マニフェストの `properties`（`nav`・`svg`・`mathml`・`scripted`）が、ページの中身と合っていること。`scripted` はスクリプトかフォーム。`svg` は、参照しているだけのページも名乗れるので、余分に書いてあっても言わない | 誤り |
| `SSG209` | ページが、整形式の XML であること | 誤り |

- 必要なのは、このライブラリだけ。Java も、外の道具も要らない。1 冊に数ミリ秒なので、毎回のビルドで動かせる。
- 自分で書き出した本でなくても確かめられる。受け取るのは、ファイルの名前だけ。
- 場所は「本のファイル/中のパス(行,桁)」の形で言う。行と桁は、XML を読むときに覚えておく。
- 止めるかどうかは、呼ぶ側が決める。識別子で選り分ければ、「これは注意にとどめる」もできる。
- EPUBCheck の代わりではない。見ているのは、規格のうち、よく起き、原因がはっきり言えるものだけ。
  スタイルシートの中の参照、メディアタイプと中身の食い違い、アクセシビリティの情報などは見ない。
  書店に出す前には、EPUBCheck でも確かめる。

## 印刷用の PDF（BookPdf）

印刷所や POD に渡すのは PDF。書き出した印刷用の EPUB を、Vivliostyle CLI に渡して PDF にする。

```csharp
await BookPdf.WriteAsync("dist/book-print.epub", "dist/book-print.pdf");
```

```csharp
await BookPdf.WriteAsync(epubFile, pdfFile, new BookPdfOptions
{
    Command = ["npx", "--yes", "@vivliostyle/cli@11.6.1"],   // 版を固定する
    CropMarks = true,                                          // トンボ
    Bleed = "3mm",                                             // 塗り足し
});
```

- やっていることは、外のプログラムをひとつ動かすことだけ。本を組むのはブラウザーの中の Vivliostyle で、
  判型・余白・柱・ノンブルは、本のスタイルシート（`@page` など）がそのまま効く。PDF のための別の書き方は無い。
- 既定では `npx --yes @vivliostyle/cli` を動かす。Node.js が要る。CLI を自分で入れているなら `Command = ["vivliostyle"]`、
  いつも同じ結果がほしいなら、版を付けて固定する。Windows では、`npx` のような名前を、探索パスから拡張子つきで探す。
- 判型（`Size`）は、書かなければスタイルシートに従う。トンボ（`CropMarks`）と塗り足し（`Bleed`）は入稿先に合わせる。
  ブラウザーを指定するときは `Browser`。CLI のほかの引数は `Arguments` にそのまま書く。
- うまくいかなかったときは、止めて、CLI が出した文を例外に載せる。プログラムが無い、時間切れ（既定 10 分）、
  終了コードが 0 でない、終わったのに PDF が無い、を区別して言う。
- **ライセンス**: Vivliostyle（CLI・本体・ビューアー）は AGPL-3.0。このライブラリは、それを含まず、結合もせず、
  利用者の機械にあるプログラムを別のプロセスとして呼ぶだけにしている。ビューアーのファイルをパッケージに入れて配る形は、
  そのパッケージに AGPL の条件が及ぶので、採らなかった。
- フォントは、組む機械に入っているものが使われる。別の機械（CI など）で作るときは、本が使うフォントをそこにも入れる。
  入っていないと、別のフォントで組まれ、ページ数も変わる。

### 採らなかった案

- **ビューアーを自分で配って、ブラウザーを自分で操る**: 前身の道具がこの形だった。細かく制御できるが、
  AGPL のファイルを配ることになり、ブラウザーの操作も抱える。CLI が同じことをしているので、任せる。
- **PDF を直接書く**: 縦書き・ルビ・禁則を備えた組版を自分で持つことになる。ブラウザーと CSS に任せる。

## まだ無いもの

- 固定レイアウトの本、表紙のページの自動生成
- スタイルシートの中の参照の検査
- EPUBCheck をビルドに組み込むこと
