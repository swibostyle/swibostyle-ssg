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
site.MapFiles("/", "Pages").Exclude("**/*.md", "**/*.razor");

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

整形済みのテキスト（`pre`）の末尾の改行は、取り除く。Markdown のコードブロックは、最後の行の後ろに改行を持つ。
ブラウザーはそこに行を作らないが、ページに組む側が 1 行と数えることがあり、ページの切れ目がずれる。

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
| 本が挙げた文字（外字） | `Gaiji` に、文字の集合と、それを描くフォントを組で渡す。本文のフォントに無い字、読む側の環境にあると当てにできない字（他の言語の漢字、人名の異体字など） | そのフォントで、文字の仮想ボディ（1em 四方）に描く。1 文字が 1 画像 |
| 濁点・半濁点の付いたかな・漢字 | かな・漢字と全角の `！`・`？` の直後に、結合文字（U+3099・U+309A）か、単独の濁点・半濁点（`゛`・`゜`）がある組のうち、合成済みの文字が無いもの | 本文のフォントで、文字の仮想ボディ（1em 四方）に描く |

- `★` や `♪`、異体字セレクターの無い `☺` は、文字のままにする。地の文の記号を、黙って絵に替えないためである。
- 「か゛」のように合成済みの文字（が）がある組は、替えない。
  ただし「う゛あ゛あ゛」のように並べると、「う゛」だけが文字のまま残り、濁点が離れて見える。
  `SpacingMarksOnVoicedKana = true` にすると、単独の濁点（`゛`・`゜`）で打った組は、合成済みの文字があっても画像にする。
  結合文字で打った組は、読む側が合成済みの文字として描くので、このときも替えない。
- 「！゛」「？゛」も画像にする。叫びの表記でよく使われ、縦書きでも字の向きが変わらない。長音（ー）のように縦書きで向きが変わる文字は、対象にしない。
- 濁点の位置は、そのフォントが「が」「ぱ」で濁点を置いている位置（描かれた範囲の右上の角）に合わせる。フォントごとの調整の値を持たずに済む。
- その位置で濁点が文字に重なるときは、重ならなくなるまで、画像の中で右上へ最も短くずらす。文字との間には、1em の 64 分の 1 のすき間を取る。
  文字は動かさない。動かすと、画像が並んだときに、横書きではベースラインが、縦書きでは中心がそろわなくなる。
  そのため、右上の角まで線がある文字では、重なりが残ることがある。そのときは、画像の中でいちばん離した位置に描く。
- 単独の濁点（`゛`）を前の文字に載せるのは、原稿ではこちらで打たれることが多いからである。`SpacingVoicedMarks = false` でやめられる。
- フォントに字形が無いときは、ビルドを止める。欠けた画像の入った本を、気付かずに出さないためである。
- 既定では 1em を 128 ピクセルで描く。`Grayscale = true` で、色の無い印刷のために濃淡だけで描く。
- 画像の大きさと位置は、本のスタイルシートが決める（`img.emoji`・`img.voiced-kana` に `width: 1em; height: 1em;` など）。
  かなの画像は、下の辺からベースラインまでが 0.12em である。
- フォントは同梱しない。本が、使うフォントのファイルを指す。

外字は、原稿には本物の文字を書いたまま、本の設定で画像にする。

```csharp
using var images = new SkiaTextImages(new()
{
    TextFont = "fonts/Body-Regular.ttf",
    Gaiji =
    [
        new("fonts/Other-Regular.ttc", CharacterSet.Of("贵买"))
        {
            FontIndex = 2,
            Readings = new Dictionary<string, string> { ["贵"] = "き", ["买"] = "か" },
        },
    ],
});
```

- 原稿に記法を足さず設定にしたのは、原稿の文字を本物のまま残すため。検索でき、印刷用の出力ではフォントの指定だけで済み、
  「本文のフォントに無い字はすべて」のように集合で言える。文字の集合は、リンターと同じ `CharacterSet`。
- `alt` には元の文字が入る。読み上げの声が知らない字は、`Readings` に読みか、同じ意味で声が読める字を書く。
  流通の手引きは、外字の画像に読み上げ用の代替テキストを求めていて、読みでも、包摂される字でもよいとしている。
  差し込み口の側では、`TextImage.Alt` がこれを運ぶ（無ければ元の文字）。
- 複数の字形を持つフォントのファイル（`.ttc`）は、`FontIndex` で何番目かを選ぶ。同じ符号でも、言語ごとに字形が違うため。
- 画像のクラスは `gaiji`（`GaijiClass`）。大きさと位置は、濁点付きのかなと同じ（1em 四方、下の辺からベースラインまで 0.12em）。
- 画像にするのはラスターで、フォントの埋め込みではない。フォントの使用許諾がそれを認めているかは、本の側が確かめる。
- `SkiaTextImages.Characters` は、画像になる文字の集合（外字と、絵文字のフォントが持つ絵文字）。原稿の文字の検査に足すと、
  意図して画像にする文字を通せる（[lint.md](lint.md)）。
- 原稿の中の一か所だけを画像にする記法（Unicode に無い字を、用意した画像で出すなど）は、まだ無い。

行を両端揃えにすると、画像と画像の間は広がらず、文字のところだけが広がる。読む側の組版がすることで、ここからは変えられない。

見つける範囲を、正規化しても 1 文字にならない並びの全体にしなかったのは、結合文字をフォントが正しく置ける文字体系まで
画像にしてしまうからである。日本語の本で実際に困る、かな・漢字と濁点の組に限った。

## 画像を加工して入れる

同じ原稿から電子書籍と印刷物を作ると、画像は印刷に合わせて用意することになる。塗り足しが付いていて、画素数も多い。
電子書籍には、塗り足しを切り落とし、書店が受け付ける大きさに縮めて入れる。

```csharp
var images = new SkiaBookImages(new()
{
    Crops = [new("/image/cover.jpg", 116, 116), new("/image/page-*.png", 35, 35)],
    MaxPixels = 4_000_000,
    MaxSide = 3200,
});
await site.WriteEpubAsync("dist/book.epub", new EpubBook { /* … */ Images = isPrint ? null : images });
```

仕組みは、文字の画像と同じく 2 つに分けた。

- **差し込み口**（`SwiboStyle.Ssg.Epub` の `IBookImages`）。本に入る画像を 1 枚ずつ受け取り、入れるバイト列を返す。
  何も返さなければ、元のまま入る。EPUB の書き出しは、画像のライブラリを持たない。
- **加工するもの**（`SwiboStyle.Ssg.TextImages` の `SkiaBookImages`）。SkiaSharp で PNG と JPEG を読み、切り落とし、縮めて、同じ形式で書く。
  文字を描くものと同じパッケージに置いたのは、頼る先が同じ SkiaSharp で、パッケージを増やす理由が無いからである。

決めたこと。

- 切り落としは、パスのパターン（`*` と `?`）ごとに、左右と上下の画素数で指定する。最初に合ったものを使う。
- 縮小は、画素数の上限（幅×高さ）と長い辺の上限のうち、厳しいほうに合わせる。縦横の比は保つ。上限の内なら、縮めない。
- 上限に既定の値は無い。書店ごとに違い、変わるものなので、本が決める。
- 切り落としも縮小も要らない画像は、読み直さずに、元のバイト列のまま入れる。画質を落とさないためである。
- 形式は変えない。変えるとファイルの名前が変わり、ページの参照とマニフェストを書き換えることになる。必要になったときに足す。
- 向き先は渡さない。印刷用では加工しない、といった出し分けは、本の `Program.cs` が、設定するかどうかで決める。
- ページの中の `viewBox` や `width`・`height` は、書き換えない。比が変わる切り落としをしたら、ページの側を合わせる。
- JPEG が向き（Exif の Orientation）を持つときは、表示される向きに直してから切り落とし、縮める。書き直すと向きの情報が落ちるためである。
- 読めない画像と、切り落とすと何も残らない指定は、ビルドを止める。

## 書誌に足すもの

パッケージ文書のメタデータは、`EpubBook` の項目から作る。それで足りないものを、本が足せる。

```csharp
new EpubBook
{
    /* … */
    Rendition = new() { Layout = "reflowable", Orientation = "auto", Spread = "auto" },
    Prefixes = new Dictionary<string, string> { ["ebpaj"] = "http://www.ebpaj.jp/" },
    Meta = [EpubMeta.Property("ebpaj:guide-version", "1.1.3"), EpubMeta.Named("original-resolution", "1600x2400")],
}
```

- `Rendition` は、本全体の組み方（`rendition:layout`・`rendition:orientation`・`rendition:spread`）。値は EPUB が決めたものだけを受け付ける。
  ページごとの指定（`rendition:layout-pre-paginated` など）は、読む順番の `Properties` に書く。
- `Meta` は、書店や読む側の環境が求める項目を、そのまま書くためのもの。`EpubMeta.Property` は `<meta property="…">値</meta>`、
  `EpubMeta.Named` は古い形の `<meta name="…" content="…"/>` になる。
- 接頭辞の付いた項目は、その接頭辞を `Prefixes` に書く。EPUB が予約している接頭辞（`dcterms`・`rendition`・`schema` など）は書かなくてよい。
  書いていない接頭辞を使うと、ビルドを止める。EPUBCheck が誤りにするものを、先に止めるためである。
- どの項目を書くべきかは、ここでは決めない。届け先の決まりに従う。

## 読みやすさについて本が言うこと（EpubAccessibility）

書店や図書館は、本が自分について言うこと（アクセシビリティのメタデータ）を読者に見せる。何も書いていない本は「不明」になる。

```csharp
Accessibility = new()
{
    AccessModesSufficient = [["textual"]],
    Features = ["alternativeText", "readingOrder", "rubyAnnotations"],
    Hazards = ["none"],
    Summary = "本文はすべてテキストで、画像には代替テキストがあります。",
},
```

- `EpubBook.Accessibility` を渡すと、`schema:accessMode`・`accessModeSufficient`・`accessibilityFeature`・`accessibilityHazard`・
  `accessibilitySummary` を書く。渡さなければ、何も書かない。値は Schema.org の語彙の綴りのまま渡す。
- ライブラリが決めるのは、確かに言えることだけ。
  - `AccessModes` が空なら `textual`、本に画像があれば `visual` も。
  - `Features` には `tableOfContents` を足す。目次のない本は書き出さないので。
  - `Hazards` を言わなければ `unknown`。害が無いこと（`none`）は、本が言う。
- 画像に代替テキストがある（`alternativeText`）、テキストだけで読み通せる（`AccessModesSufficient` の `textual`）といったことは、
  作った側の主張なので、自動では書かない。原稿のリンター（`AddAccessibility()`）は確かめる助けになるが、主張の裏付けにはならない。
- `ConformsTo`（`EPUB Accessibility 1.1 - WCAG 2.2 Level AA` など）は、誰がそう判断したか（`CertifiedBy`）と組で書く。
  片方だけではビルドを止める。規格がそう求めている。
- `none`・`unknown` をほかの値と並べる、空白を含む値、といった食い違いもビルドを止める。語彙に無い値かどうかは見ない。語彙は増えるので。
- 目次の `nav` には、`epub:type="toc"` に加えて `role="doc-toc"` を書く。`epub:type` だけでは読み取らない支援技術があるため。
- ページの一覧（`page-list`）と改ページの印は、まだ無い。紙の本と同じページ番号で引けるようにするためのもの。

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
規格への適合は EPUBCheck で確かめる。見本の本は、電子書籍用も印刷用も、EPUBCheck 5.4.0 でエラーも警告も無かった。
EPUBCheck は別のリポジトリのパッケージから動かす（「EPUBCheck で確かめる」）。見本の本は、それを参照していない。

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

## EPUBCheck で確かめる

書店は、受け取った本を EPUBCheck で確かめる。その EPUBCheck を、ビルドの中で Java なしで動かすものは、
[swibostyle-ssg-extensions](https://github.com/swibostyle/swibostyle-ssg-extensions) の `SwiboStyle.Ssg.Extensions.EpubCheck` にある。
返すのは、ほかの検査と同じ `SiteDiagnostic` である。

このリポジトリに置かない理由は 3 つある。

- **ライセンスが違う**。EPUBCheck を .NET の中で動かす IKVM は、OpenJDK のクラスライブラリ（GPLv2 にクラスパス例外を付けたもの）を持つ。
  EPUBCheck が使うライブラリには、MPL のものがある。このリポジトリは、MIT と両立するものだけで保つ。
- **大きく、遅い**。変換に時間がかかり、出力も大きい。変換済みのものを配るには、上のライセンスのものを同梱することになる。
- **Native AOT では動かない**。求められたときに描くモジュールから届く所では、使えない。

## 印刷用の PDF（BookPdf）

印刷所や POD に渡すのは PDF。書き出した印刷用の EPUB を、この機械のブラウザーで Vivliostyle のビューアーに開かせ、
組み終わったものを印刷して PDF にする。Node.js も npm も要らない。

```csharp
await BookPdf.WriteAsync("dist/book-print.epub", "dist/book-print.pdf");
```

```csharp
await BookPdf.WriteAsync(epubFile, pdfFile, new BookPdfOptions
{
    CropMarks = true,   // トンボ
    Bleed = "3mm",      // 塗り足し
});
```

### 手順

1. EPUB を一時フォルダーに展開し、コンテナーのファイルからパッケージ文書の場所を読む。
2. ビューアーと展開した本を、この機械からしか届かないアドレス（`localhost` の空いているポート）で配る。
   アドレスの先頭には、その回かぎりの名前を付ける。たまたま開いている別のページから、本の場所を当てられない。
3. ブラウザーを、画面なし・その回かぎりのプロファイルで起動し、DevTools のプロトコルで話す。
   使うのは .NET にあるもの（プロセスと WebSocket）だけで、パッケージは足していない。
4. ビューアーに本を開かせ、組み終わる（`readyState` が `complete`、フォントの読み込みも終わり）のを待つ。
5. 印刷用のメディアに切り替えて PDF にし、小分けに受け取ってファイルに書く。ブラウザーを終わらせ、一時フォルダーを消す。

本を組むのはブラウザーの中の Vivliostyle で、判型・余白・柱・ノンブルは、本のスタイルシート（`@page` など）がそのまま効く。
PDF のための別の書き方は無い。

### 設定

- **ブラウザー**: DevTools のプロトコルを話すもの（Chrome・Chromium・Edge）。`BookPdfTools.Browser`、無ければ、
  よくある名前を探索パスから、よくある置き場所（Windows・macOS）から探す。
  起動時の引数は `BrowserArguments`。サンドボックスを作れない環境（コンテナーや CI）では `--no-sandbox` を渡す。
- **機械ごとの設定は、本のプログラムが読んで、束で渡す**: ブラウザーや Ghostscript がどこにあるかは機械ごとに違う。
  ライブラリは、環境変数も設定ファイルも自分では読まない。機械ごとの項目は `BookPdfTools` ひとつにまとめてある
  （`Browser`・`BrowserArguments`・`ViewerDirectory`・`ViewerCache`・`Ghostscript`）。本の `Program.cs` が設定から
  この型に束ねて読み、`BookPdfOptions.Tools` と `BookPdfPressOptions.Tools` に同じ値を渡す。

  ```csharp
  var tools = configuration.GetSection("Pdf").Get<BookPdfTools>() ?? new BookPdfTools();
  await BookPdf.WriteAsync(epubFile, pdfFile, new BookPdfOptions { Tools = tools, CropMarks = true });
  await BookPdfPress.WriteAsync(pdfFile, pressFile, new BookPdfPressOptions { Tools = tools });
  ```

  見本の本は `Microsoft.Extensions.Configuration` で `appsettings.json`、`appsettings.Local.json`（コミットしない）、
  環境変数（`Pdf__Browser` など）の順に読む。本が決める値（判型・トンボ・色）は、この型に入れない。
  ライブラリは設定を読む部品に依存しない。束ねられるように、型を素直な形（公開のプロパティだけ）にしてあるだけ。
  - 0.14 までは、ライブラリが `SWIBO_BROWSER` などの環境変数を読んでいた。パッケージが、呼び出しに現れない所から
    振る舞いを変えるのは分かりにくいので、やめた。どこから読むか、何という名前にするかは、本が決める。
- **しおり**: `Outline`（既定で有効）。ブラウザーが、組んだページの見出し（h1〜h6）から、段の深さどおりに書く
  （DevTools の `Page.printToPDF` の `generateDocumentOutline`）。色の置き換えや Ghostscript の変換の後も残る。
  本の目次（nav）からではないので、目次に載せていない見出しもしおりになり、画面に出ない見出しはならない。
  この引数を知らない古いブラウザーでは、しおりが付かないだけで、PDF はできる。
- **判型・トンボ・塗り足し**: `Size`・`CropMarks`・`Bleed` は、`@page` の規則にして、ビューアーにスタイルとして渡す。
  値は CSS の書き方で、`;` や波括弧を含むものは断る（規則の外に書き足せない）。
- **時間切れ**: 全体で既定 10 分。

### ビューアー（BookPdfViewer）

ビューアーは静的なファイル一式で、AGPL-3.0。このライブラリには入れていない。

- `BookPdfViewer.EnsureAsync()` が、決まったひとつの版（`BookPdfViewer.Version`）のパッケージを、公開元から一度だけ取ってくる。
  取るのはファイルひとつで、依存をたどらず、スクリプトも動かさない。
- 取ったものの SHA-512 が、ライブラリに書いてある値と同じときだけ展開する。違えば、何も展開せずに止まる。
  版を上げるのは、ライブラリの版を上げるとき。
- 置き場所は、利用者のローカルのアプリケーションデータ。`BookPdfTools.ViewerCache` で変えられる。
- ネットワークの無い環境では、別の手段で取ったパッケージを `BookPdfViewer.InstallAsync` で展開するか（同じ検査を通る）、
  `BookPdfTools.ViewerDirectory` でビューアーのフォルダーを指す。
- **ライセンス**: 配っているのは公開元で、このライブラリのパッケージには一行も含まれない。ブラウザーの中で動き、
  このライブラリとは HTTP とブラウザーを介してしか関わらない。ビューアーのファイルを同梱する形は、
  そのパッケージに AGPL の条件が及ぶので、採らなかった。

### 仕上がり枠と裁ち落とし枠

トンボや塗り足しを付けると、ビューアーはページより大きい用紙に組む。ブラウザーが書く PDF には用紙の大きさしか無いので、
ページがどこで終わるか（仕上がり枠 `TrimBox`）と、塗り足しがどこまでか（裁ち落とし枠 `BleedBox`）を書き足す。

- 位置は、印刷の前に、ビューアーが組んだページから読む（用紙の大きさと、塗り足しの箱の位置と幅）。
  判型を本のスタイルシートが決めていても、オプションで決めていても、同じに働く。ページごとに違ってもよい。
- 用紙とページが同じ大きさのとき（トンボも塗り足しも無いとき）は、何も書かない。

### 印刷の色（BookPdfOptions.Colors）

ブラウザーは、色をすべて RGB で PDF に書く。そのまま CMYK に変換すると、黒い文字が 4 色の掛け合わせになり、
トンボも版ごとに違う濃さになる。変換の側は、その色が何のつもりだったかを知らない。
そこで、本が「この RGB の値は、印刷ではこの色」という表を持ち、PDF の中の色の指定を書き換える。

```csharp
Colors = new Dictionary<string, BookPdfColor>
{
    ["#000000"] = BookPdfColor.BlackOnly,                          // 黒い文字は墨 1 色
    ["#010101"] = BookPdfColor.Registration,                       // トンボは全部の版に出る色
    ["#e60012"] = BookPdfColor.Cmyk(0, 1, 0.9, 0),                 // 決まった掛け合わせ
    ["#1d3557"] = BookPdfColor.SpotInk("DIC 2251", 1, 0.8, 0.4, 0.3), // 特色（後ろは、校正で代わりに出す掛け合わせ）
}
```

- **スタイルシートは RGB のまま**。画面でも EPUB でも同じ色に見え、印刷のときだけ意味が付く。
- **トンボ**: ビューアーは、トンボを `#010101` で描く（黒 `#000000` と見分けられるように）。
  表で `Registration` にすると、PDF の「全部の版」の色（`Separation /All`）になる。
- 書き換えるのは、塗りと線の色を RGB で指定する命令（`rg`・`RG`）。ページの内容のほか、ページに置かれた部品（フォーム）、
  繰り返しの模様、Type 3 のフォントの字の中も見る。特色とレジストレーションは色空間として定義し、
  その命令が使う資源（ページ、または部品自身）に足す。
- **書き換えないもの**: 画像、グラデーション、表に無い色。表に無い色はそのまま残る（思いがけず変換されることが無い）。
  何が残っているかは、検査（`BookPdfChecker.Check(pdf, rgb: true)`）が色とページで知らせるので、それを見て表を埋める。
- 変更は、PDF の決まりに従って、ファイルの末尾に足す形で書く（差分更新）。ブラウザーが書いた部分には触らない。
  その代わり、置き換え前の内容もファイルに残るので、大きさは少し増える（62 ページの本で 3 割ほど）。
- 作ってある PDF にあとから掛けるときは `BookPdf.ReplaceColors(pdfFile, colors)`。表の色がひとつも無ければ、ファイルに触らない。
- 確かめ方: 版ごとに出力して見る（Ghostscript の `tiffsep` など）。置き換える前は文字が 4 版すべてに出て、
  置き換えたあとは、文字は墨の版だけ、トンボは全部の版、特色はその名前の版だけに出る。

### うまくいかなかったとき

止めて、書きかけの PDF を消し、理由を例外で言う。ブラウザーが見つからない、起動できない、すぐ終わった、
時間切れ、ビューアーが 1 ページも組まなかった、ブラウザーが命令を断った、を区別する。
ブラウザーが起動時に出した文と、ページの中のエラー（例外と `console.error`）を、最後の 20 行まで添える。

### まだ無いもの（PDF）

- フォントは、組む機械に入っているものが使われる。別の機械（CI など）で作るときは、本が使うフォントをそこにも入れる。
  入っていないと、別のフォントで組まれ、ページ数も変わる。

### 採らなかった案

- **Vivliostyle CLI を呼ぶ**: いちど実装した。しおりや入稿向けの変換まで任せられるが、Node.js と npm が要り、
  入れると数百のパッケージが付いてくる。.NET の本のプロジェクトに、その依存と供給網を持ち込まないことを選んだ。
- **CLI を単体の実行ファイルに固めて配る**: 固めたものは AGPL の成果物の配布になり、ブラウザーは結局別に要る。
- **公開されているビューアーのページを開く**: いちばん軽いが、版を固定できず、ネットワークが要り、
  よそのページのスクリプトに毎回原稿を読ませることになる。
- **ブラウザーを操るライブラリを足す**: 使う命令は十ほどで、プロセスと WebSocket で足りる。
- **PDF を直接書く**: 縦書き・ルビ・禁則を備えた組版を自分で持つことになる。ブラウザーと CSS に任せる。

## 入稿用のファイルにする（BookPdfPress）

印刷所が求めるのは、多くの場合 PDF/X-1a：PDF 1.3、色は CMYK か特色かグレー、フォントは埋め込みか輪郭、
どの印刷条件のためのファイルかの宣言つき。ブラウザーの PDF からそこへ持っていくのは Ghostscript に任せる。

```csharp
await BookPdf.WriteAsync(epubFile, pdfFile, new BookPdfOptions { CropMarks = true, Bleed = "3mm", Colors = … });
await BookPdfPress.WriteAsync(pdfFile, "dist/book-press.pdf");
```

- **やること**（既定）: PDF/X-1a にする、残っている RGB を CMYK に変換する、フォントをすべて輪郭にする（Type 3 も無くなる）。
  `Colors` で `Gray`（墨 1 色の本）や `Unchanged`、`OutlineFonts = false`、`PdfX = false` を選べる。
  RGB を残したまま PDF/X-1a にはできないので、その組み合わせは断る。
- **先に印刷の色を決めておく**: `BookPdfOptions.Colors` で置き換えた色（CMYK・特色・レジストレーション）は、
  変換を素通りする。変換されるのは、表に無かった色と画像だけ。順番を逆にすると、黒い文字が 4 色の黒になる。
- **印刷条件**: `OutputCondition` に、ICC の登録名を書く。既定は `JC200103`（Japan Color 2001 Coated）。
  `IccProfile` にプロファイルのファイルを渡すと、それで変換し、出力インテントに埋め込む。渡さなければ、
  Ghostscript の持つ CMYK のプロファイルで変換し、出力インテントは名前だけを持つ。
  プロファイルは配布の条件がそれぞれ違うので、このライブラリには入れていない。
- **動かし方**: 外のプログラムとして呼ぶだけ。`BookPdfTools.Ghostscript`（プログラムと、その前置きの引数）、
  無ければ `gs`（Windows では `gswin64c`）。Ghostscript が WSL の中にあるなら `["wsl", "gs"]` を渡す。
  そのときは、渡すパスを Linux 側から見た形（`C:\a\b` を `/mnt/c/a/b`）に書き換える。
  これも機械ごとの設定なので、本のプログラムが読んで渡す（上の「設定」）。
- PDF/X の宣言は、pdfmark で書いた小さなファイルにして、PDF の前に渡す（題名の予備、PDF/X-1a であること、出力インテント）。
  ファイルは一時フォルダーに作り、終わったら消す。Ghostscript は `-dSAFER` で動かし、読むのを許すのはプロファイルだけ。
- うまくいかなかったときは、止めて、Ghostscript が出した文を例外に載せる。プログラムが無い、時間切れ（既定 10 分）、
  終了コードが 0 でない、終わったのにファイルが無い、を区別して言う。
- **ライセンス**: Ghostscript は AGPL-3.0。このライブラリは、それを含まず、結合もせず、利用者の機械にあるプログラムを
  別のプロセスとして呼ぶだけにしている。
- 確かめ方: できたファイルを検査に掛ける（`BookPdfChecker.Check(file, rgb: true)` が何も言わないこと）。
  PDF/X-1a として正しいかの検査（プリフライト）は、このライブラリには無い。入稿先か、その道具で確かめる。

### 採らなかった案（入稿用の変換）

- **既存の Node.js の道具を移植する**: 同じく Ghostscript を呼ぶ薄い道具がある。中身は引数の組み立てなので、
  移植せず、Ghostscript の説明書と pdfmark の説明書から書いた。プロファイルを同梱する形も採らなかった。
- **色の変換を自分で書く**: 色の管理（ICC）のエンジンと、画像の読み書きを抱えることになる。
- **輪郭化を自分で書く**: フォントの中身を読んで、字を図形に直すことになる。Ghostscript がすでに持っている。

## 書き出した PDF を確かめる（BookPdfChecker）

印刷所によっては受け取らない PDF がある。送る前に分かるよう、書き出した PDF を読んで知らせる。

```csharp
BookPdfChecker.Check("dist/book-print.pdf").Write();
```

```
dist/book-print.pdf: warning SSG302: The font 'Hand' is a Type 3 font (pages 1-3, 7). …
```

| 番号 | 見るもの | 重さ |
| --- | --- | --- |
| `SSG301` | PDF として読めること（暗号化されたものは読まない） | 警告 |
| `SSG302` | Type 3 のフォントが無いこと | 警告 |
| `SSG303` | フォントが埋め込まれていること | 警告 |
| `SSG304` | 塗りや線の色が RGB で指定されていないこと（`rgb: true` のときだけ見る。色ごとに 1 件） | 警告 |
| `SSG305` | 画像が RGB でないこと（`rgb: true` のときだけ見る） | 警告 |

- フォントひとつにつき 1 件で、使っているページを範囲で添える。ページの中に置かれた部品（フォーム）が使うフォントも、そのページのものとして数える。
- **Type 3 がなぜ出るか**: ブラウザーは、輪郭のまま埋め込めない字（ビットマップやカラーの字、機械的に作った太字・斜体、
  埋め込みを許さないフォント）を、描画の手順として PDF に書く。それが Type 3。直し方は、フォントを替えるか、
  外の道具で輪郭に変えること。この検査は見つけるだけで、直さない。
- 重さはどれも警告。受け取るかどうかは入稿先しだいなので、止めるかどうかは本の側が決める（`HasErrors` を見るか、番号で選ぶ）。
- 読むための部品（`Pdf/` の下、内部）は、PDF のうち要るところだけを読む：相互参照（表とストリーム、過去の版）、
  オブジェクトストリーム、よくある圧縮（Flate と、その予測）。.NET にあるものだけで書いてあり、パッケージは足していない。
  描画の内容は、色を指定する命令を探すところまでしか読まない。画像の中身は見ない。
- `rgb: true` は、CMYK で入稿するファイルのためのもの。RGB のまま受け取る入稿先（多くの POD）では要らないので、既定では見ない。

## まだ無いもの

- 固定レイアウトの本、表紙のページの自動生成
- 画像の形式の変換（PSD から PNG など）
- スタイルシートの中の参照の検査
