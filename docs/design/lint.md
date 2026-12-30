# 原稿を確かめる（リンター）

書き出す前に、原稿そのものを見る。`SourceLinter` が受け持つ。

```sh
dotnet run -- lint     # 見つけたものを並べて終わる。誤りがあれば、終了コードは 1
```

```
Pages/xhtml/chapter-2.md(18,1): warning SSG101: A level 4 heading follows a level 1 heading. Go one level deeper at a time.
Pages/xhtml/chapter-2.md(20,1): error SSG103: 'none.md' leads to 'xhtml/none.md', and the content directory has no such file.
```

## 確かめる場所はふたつある

| | 見るもの | 言えること |
| --- | --- | --- |
| リンター（この文書） | 書き出す前の原稿 | 書いた人のファイルと行。文章そのものについての決まり |
| バリデーター（[本の書き出し](book.md) の `EpubChecker`） | 書き出したもの（`.epub`） | できあがりが規格に合うか |

どちらも、見つけたものを同じ型（`SiteDiagnostic`）で返す。ひとつの一覧に、両方を並べられる。

## 見つけたもの（SiteDiagnostic）

- 持つのは、ルールの識別子（`SSG101`）、重さ（`Info`・`Warning`・`Error`）、文、ファイル、行、桁。行と桁は 1 から数える。
- `ToString()` は、コンパイラーが出すのと同じ形（`ファイル(行,桁): warning 識別子: 文`）にする。
  エディターも、ビルドのサーバーも、この形の行を読んで、その場所を開ける。別の形式（SARIF など）は、まだ無い。
- 関わる基準（`References`）を持てる。`WCAG 1.1.1` のような短い名前の並びで、`ToString()` は文の後ろに括弧で添える
  （`… (WCAG 1.1.1; EPUB Accessibility 1.1)`）。ルールが `ISourceRule.References` で名乗り、そのルールの見つけたものすべてに付く。
  文に埋め込まず欄にしたのは、後で別の形式で書き出すときや、基準で選ぶときに取り出せるようにするため。
  基準は、ルールがなぜあるかを言うもの。見つけたものが 0 件でも、その基準に適合しているとは言えない。機械で決まる一部しか見ていない。
- `Write()` は、1 件を 1 行で書き、誤り（`Error`）が 1 件でもあったかを返す。止めるかどうかは、呼ぶ側が決める。

## プログラムの形

```csharp
var linter = SourceLinter.CreateDefault()
    .Add(new FrontMatterKeys(["htmlClass", .. EpubSpineItem.FrontMatterKeys]))
    .Add(new BookMarkup(), DiagnosticSeverity.Error);

if (args is ["lint"])
{
    return linter.CheckMarkdown("Pages", Book.Markdown).Write() ? 1 : 0;
}
```

- ルールは、ほかのものと同じく `Program.cs` で並べる。設定のファイルは持たない。
- `Add` は、同じ識別子のルールがあれば置き換える。重さは、ルールではなく、並べる側が決める（既定は `Warning`）。
  同じルールでも、ある本では誤り、別の本では注意、ということがあるため。`Remove("SSG102")` で外せる。
- ビルドの中でも同じものを呼べる。見本の本は、書き出す前に確かめ、誤りがあれば止まる。
  プレビューでは、止まった理由がページに出る。
- Markdown の読み方（ルビの記法など）は、サイトと同じ `MarkdownOptions` を渡す。構文木が、サイトが読むものと同じになる。

## ルール

ルールは、ひとつのインターフェース（`ISourceRule`）の小さなクラス。ファイルをひとつ受け取り、見つけたものを報告する。

```csharp
public sealed class LongParagraphs(int limit) : ISourceRule
{
    public string Id => "PROSE001";

    public void Check(SourceDocument document, SourceReport report)
    {
        foreach (var paragraph in document.Syntax.Descendants<ParagraphBlock>())
        {
            if (paragraph.Span.Length > limit)
            {
                report.Add(paragraph, $"The paragraph has {paragraph.Span.Length} characters; the limit is {limit}.");
            }
        }
    }
}
```

- `SourceDocument` が渡すのは、ファイルの名前、全文、メタデータの欄、構文木（Markdig のもの）、内容のディレクトリにあるファイルの一覧。
- 場所は、構文木の節を渡せば（`report.Add(node, …)`）、ファイルの行と桁に直る。メタデータの欄の分だけ、ずれを足している。
  メタデータの欄のキーは `report.AddAtKey(key, …)` で指す。
- 構文木は、サイトがページにするときと同じ手順で作る（字の間の改行を取り除くところまで同じ）。
- 構文木を Markdig の型のまま渡している。包み直すと、ルールが見られるものが、包んだ分だけになる。
  文章のルールは、段落・強調・ルビなど、細かいところまで見たい。

### はじめから入っているもの

| 識別子 | クラス | 見つけるもの | `CreateDefault` での重さ |
| --- | --- | --- | --- |
| `SSG100` | （リンター自身） | 読めないメタデータの欄 | 誤り |
| `SSG101` | `HeadingLevels` | 段を飛ばした見出し（`##` の次に `####`） | 注意 |
| `SSG102` | `SingleTitle` | 2 つ目の `#` の見出し | 注意 |
| `SSG103` | `LinkTargets` | 内容のディレクトリに無いファイルへの、相対のリンクと画像 | 誤り |
| `SSG104` | `FrontMatterKeys` | 誰も読まないメタデータのキー（綴りや大文字小文字の違い） | 注意 |
| `SSG151` | `BookMarkup`（EPUB のパッケージ） | 本に載せられないもの（`<script>`・`<form>`・`<iframe>` など、よそのホストの画像） | 入っていない。本が足す |

- `SSG103` は、ディレクトリの外へ出るリンク、`/` で始まるリンク、ディレクトリへのリンク（`/` で終わるもの、
  ディレクトリの名前、拡張子を省いた Markdown の名前）は見ない。
  その先に何があるかは、サイトの組み立て（`MapFiles` など）が決めることで、原稿だけからは分からない。
- `SSG104` が知っているのは、ライブラリが読むキーだけ。レイアウトが読むキーは、プロジェクトが教える。
  本の読む順番のキーは `EpubSpineItem.FrontMatterKeys` にある。
- 文章についてのルール（表記のゆれ、ルビの付け方、文の長さ、語の一覧）は、入れていない。
  決まりは本ごとに違うので、パッケージやプロジェクトが足すものとする。

## 文字のルール

見た目では分からない文字の誤りを見る。どれも `CreateDefault` には入っていない。本が、要るものを足す。

```csharp
var body = SkiaCharacterSets.FromFont("fonts/Body-Regular.ttf");

var linter = SourceLinter.CreateDefault()
    .Add(new RadicalCharacters(), DiagnosticSeverity.Error)
    .Add(new PastedCharacters(), DiagnosticSeverity.Error)
    .Add(new InvisibleCharacters())
    .Add(new CharacterForms())
    .Add(new UnnormalizedText())
    .Add(new AllowedCharacters(body, "the font of the body", "BOOK001"))
    .Add(new AllowedCharacters(CharacterSet.FromFile("etc/store-characters.txt"), "the list of the store", "BOOK002"));
```

| 識別子 | クラス | 見つけるもの |
| --- | --- | --- |
| `SSGC001` | `RadicalCharacters` | 漢字のつもりで書かれた部首（U+2F92 の「⾒」。正しくは U+898B の「見」）。直す先の漢字を添える |
| `SSGC002` | `PastedCharacters` | 貼り付けの残り。1 文字になった合字（U+FB01）、ソフトハイフン、置換文字（U+FFFD）、私用領域の文字 |
| `SSGC003` | `InvisibleCharacters` | 見えない文字。制御文字、書式文字（ゼロ幅スペース、向きの制御）、普通・改行なし・全角のほかの空白 |
| `SSGC004` | `CharacterForms` | 書いた環境で符号が分かれる文字（波ダッシュ U+301C と全角チルダ U+FF5E など）の混在 |
| `SSGC005` | `UnnormalizedText` | 合成されていない文字（「か」と U+3099）と、正規化で別の字に置き換わる互換文字 |
| `SSGC006` | `AllowedCharacters` | 渡した文字の集合に無い文字 |

- **部首**: PDF から写した文章に入りやすい。PDF がひとつのグリフに複数の符号を挙げていると、写す側が部首のほうを選ぶことがある。
  見た目は同じで、検索・読み上げ・ルビがすべて外れる。対応する漢字は Unicode の資料（Equivalent_Unified_Ideograph）から引く。
- **見えない文字**: 通すのは、普通の空白・改行なしの空白（U+00A0）・全角の空白（U+3000）・ゼロ幅接合子と非接合子・タブと改行。
  ほかは、読む側のソフトによって扱いが分かれる。使える空白をこの範囲に限っている書店がある。通したい符号は、引数で足す。
- **符号が分かれる文字**: Shift_JIS の同じ符号が、Windows とそれ以外とで別の Unicode の符号に直される組がある
  （波ダッシュ、双柱、マイナス、セント、ポンド、否定）。どちらが正しいとは決めない。
  引数なしでは、ひとつのファイルが両方で書いているときだけ言う。`new CharacterForms(CharacterFamily.Jis)` のように片方を選ぶと、もう片方をすべて言う。
  ダッシュ（U+2014 と U+2015）は、混在だけを見る。
- **正規化**: 見るのは、文字とその次の文字の組だけ。結合文字の並び順が正規化で変わる場合は見つけない。
  人名の異体字など、互換文字をわざと使うところは、原稿の側で止める（「原稿の側で止める」）。
- **文字の集合**（`CharacterSet`）: フォントが持つ文字や、書店のビューアが表示できる文字を表す。作り方は三つ。
  - `SkiaCharacterSets.FromFont(file)`（TextImages のパッケージ）: フォントのファイルがグリフを持つ文字。
  - `CharacterSet.FromFile(file)`: 1 行に 16 進の符号をひとつ（`2f9f4`・`U+3042`）、または範囲（`3041-3096`）。`#` より後は読まない。
  - `CharacterSet.BasicMultilingualPlane`・`FromRanges`・`Of`・`Union`。
- 画像になる文字は通す。`SkiaTextImages.Characters`（外字と絵文字）を `Union` で足す。
  `new AllowedCharacters(body.Union(images.Characters), "the fonts of the book", "BOOK001")`。意図した外字は静かになり、意図しない字だけが残る。
- 集合のファイルを読む形にしたのは、表を公開できないことがあるため。表は本のリポジトリや手元に置いたまま使える。
  ライブラリが持つのは、仕組みと、公開されている規格から決まる集合だけ。
- `AllowedCharacters` は、同じ文字をファイルごとに 1 回だけ、最初の場所で言い、回数を添える。
  コメントで止めた行は数えない。止めた行が最初の場所でも、ほかの行の同じ文字は言う。混在を見る `CharacterForms` も同じ。
  いくつかの場所をひとつにまとめるルールは、`SourceReport.IsOff(line)` で、その行が止められているかを尋ねる。
  集合ごとに別の識別子を渡せば、ひとつのリンターにいくつも並べられる。
- 識別子は、分野ごとに接頭辞を分ける。文字のルールは `SSGC`。`SSG` に数字だけの識別子は、原稿の構造（100 番台）と、
  できあがった EPUB の検査（200 番台。[book.md](book.md)）が使っている。分野が増えても番号の帯を取り合わないようにするため。
  識別子が表すのはこのライブラリのルールで、外の規格の条項ではない。ひとつのルールが複数の規格に関わることがあるので。
- 文字のルールは、ファイルの全文（メタデータの欄も、コードの囲みの中も）を見る。写し間違いは、どこにあっても誤りなので。

### 実行環境の文字の資料に頼らない

.NET の正規化（`string.Normalize`）は、実行環境の資料（ICU）を使う。資料を持たない設定（`InvariantGlobalization`）では、
ASCII のほかは何も変えない。このリポジトリも、エッジのモジュールも、その設定で動く。
同じ原稿に、機械によって違う答えを出さないよう、要る分だけを Unicode Character Database から作って持つ（`CharacterData.cs`）。
部首と漢字の対応、1 文字に置き換わる文字、2 文字を 1 文字にする組み合わせの三つ。

## アクセシビリティのルール

読み上げで聞く読者や、拡大して読む読者が受け取れないものを見る。識別子は `SSGA` で始まる。
`AddAccessibility()` がまとめて足す（重さは引数。既定は注意）。`CreateDefault` には入っていない。

| 識別子 | クラス | 見つけるもの | 関わる基準 |
| --- | --- | --- | --- |
| `SSGA001` | `ImageAlternativeText` | 代替テキストの無い画像 | WCAG 1.1.1、EPUB Accessibility 1.1、経済産業省のガイドブック 2.4.1 |
| `SSGA002` | `AdjacentRubies` | 1 文字ずつルビを振った語（`漢《かん》字《じ》`） | ガイドブック 2.3.2 |
| `SSGA003` | `RubyEmphasisMarks` | ルビで書いた傍点（`｜大事《・・》`） | ガイドブック 2.3.3 |
| `SSGA004` | `RubySmallKana` | ルビに小書きのかなが一つも無く、要りそうな読みがあるファイル | ガイドブック 2.3.1 |
| `SSGA005` | `SpacedWords` | 空白で字間を空けた語（`目　次`） | WCAG 1.3.2、ガイドブック 2.2.4 |
| `SSGA006` | `LinkText` | 行き先の分からないリンクの文言（「こちら」） | WCAG 2.4.4、ガイドブック 2.2.5 |

- 「経済産業省のガイドブック」は「アクセシブルな EPUB 制作のためのガイドブック」（2026 年）。見つけたものの中では `METI guidebook` と書く。
- **代替テキスト**: Markdown の `![](map.png)` は、書き忘れなのか飾りなのかが分からない。飾りは `![](rule.png){role=presentation}`
  （または `{aria-hidden=true}`）と書いて、そうと言う。HTML で書いた `img` は、`alt` の属性が無いものだけを言う。`alt=""` は飾りと読む。
- 代替テキストの中身（ファイル名だけ、など）は、まだ見ない。
- **1 文字ずつのルビ**: 親文字とルビの両方を読み上げる環境では、「かん かん じ じ」になる。語にひとつのルビなら「かんじ かんじ」。
  言うのは、親文字が 1 文字のルビが続くときだけ。2 文字以上の語が並ぶ（`東京《とうきょう》都《と》`）のは、語ごとのルビなので言わない。
- **ルビの拗促音**: 紙の本の習慣で並字にしたルビ（「しようかき」）は、読み上げで別の語になる。ただ「使用（しよう）」のように
  正しい並字もあり、読みだけからは決められない。そこで、ファイルの中のルビに小書きがひとつも無く、要りそうな読み
  （い段のかなの後の「や・ゆ・よ」、か・さ・た・ぱ行の前の「つ」）があるときに、ファイルにつき 1 回だけ言う。
  小書きを使っているファイルは、使い分けていると見て、言わない。
- **空白で空けた語**: 1 文字ずつが空白で区切られた、かな・漢字の並びを言う。分かち書き（2 文字以上の語の間の空白）は言わない。
  見るのは地の文で、コードの中は見ない。
- **リンクの文言**: 「こちら」「here」のような、決まった語だけを言う。注の印（`※1`）や、記号・数字だけの文言は言わない。
- ルビのルールが見るのは、ルビの記法（`｜親文字《よみ》`）で書いたもの。HTML の `ruby` で書いたものは見ない。
- 識別子に規格の名前（`WCAG…`）を使わないのは、ひとつのルールが複数の規格に関わるためと、
  識別子が規格への適合の判定のように読めてしまうため。規格の版が変わっても、原稿の抑止のコメントに書かれた識別子は動かさない。

## 原稿の側で止める

```markdown
<!-- lint-disable-next-line SSG101 -->
#### ここだけは段を飛ばす

<!-- lint-disable SSG103 -->
…この間は SSG103 を言わない…
<!-- lint-enable SSG103 -->
```

- 識別子を書かなければ、すべてのルールについて言ったことになる。識別子は、空白かカンマで区切って並べられる。
- ファイル全体については、メタデータの欄に `lintDisable: [SSG101, SSG102]` と書く。
- コメントは、構文木から拾う。コードの囲みの中に書いた同じ文字は、コメントではないので効かない。

## 採らなかった案

- **設定のファイル（`.lintrc` のようなもの）**: ルールも重さも、ほかの組み立てと同じ場所（`Program.cs`）で言えば足りる。
  読む場所を増やさない。
- **重さをルールが決める**: 同じルールの重さは、本によって変わる。並べる側に置いた。
- **正規表現だけで原稿を見る**: 行は指せるが、コードの囲みの中と外を区別できない。サイトが読むのと同じ構文木を見る。

## まだ無いもの

- `.md.razor`・Razor のページ・スタイルシート・本の設定を見るルール。今は Markdown のファイルだけ。
- 向き先（`epub`・`print`）ごとの重さ。書店が受け付けないスタイルの検査。
- 文字の集合のうち、規格から決まるもの（JIS X 0208・JIS X 0213・Adobe-Japan1 の各水準）。
- 本をまたいだ混在（章ごとに違う波ダッシュ）。今は、ファイルの中の混在だけ。
- アクセシビリティのルールの残り。ルビのある箇所と無い箇所が混ざる語（本全体を見る必要がある）、顔文字、
  代替テキストの中身、色のコントラスト。基準で選んで足す入口。
- 自動の修正。SARIF や、ビルドのサーバーの注釈の形式での出力。外の文章用の道具への橋渡し。
