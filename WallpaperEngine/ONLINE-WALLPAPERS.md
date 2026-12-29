# WallpaperThing – online háttérkép-források

A meglévő WallpaperEngine nevű projekt 2.2.0-s forrásához hozzáadott funkció.
A program saját Avalonia/LibVLC lejátszója változatlanul használható; nincs Steam,
Wallpaper Engine, saját szerver, API-kulcs vagy fiókfüggőség.

## Futtatás Windows alatt

1. Bontsd ki a ZIP-et egy új mappába. A meglévő projektedről tarts biztonsági másolatot.
2. Nyisd meg a `WallpaperEngine.csproj` fájlt Visual Studio-ban; állítsd a platformot x64-re.
3. NuGet restore, majd Build / Run. Parancssorból:
   ```powershell
   dotnet restore WallpaperEngine.csproj
   dotnet build WallpaperEngine.csproj -c Debug -p:PlatformTarget=x64
   dotnet run --project WallpaperEngine.csproj -p:PlatformTarget=x64
   ```
4. Jobb kattintás a tálcaikonon → **Online hátterek**.
5. Írj be például `forest`-öt, válaszd a Minden forrás opciót és nyomd meg a
   Keresés gombot. Üres keresővel a források kezdőlistája nyílik meg.
6. Válassz egy találatot → Letöltési lehetőségek → minőség → Letöltés a médiamappába.
7. A videó a Beállításokban már megadott médiamappába kerül, és a
   diavetítés fájllistája frissül. A Beállítás háttérnek gomb
   azonnal kiválasztja (a meglévő többmonitoros és diavetítési szabályok mellett).
   A program a forrásoldalt is meg tudja nyitni, például ha a letöltési végpont
   megváltozott vagy a háttéroldal browser-only választ ad.

A csomagban eredetileg nem volt libvlc.zip és Assets/avalonia-logo.ico.
A csproj feltételesen ágyazza be a libvlc.zip-et: ha nincs ott, a korábban
is hivatkozott VideoLAN.LibVLC.Windows NuGet-ből tölti be a LibVLC-t.
Ha visszateszed a saját libvlc.zip-edet, az eredeti kicsomagolós indítás marad.
A tálcaikonhoz egy egyszerű helyettesítő ikont készítettem (Assets/wallpaperthing.ico).
Az eredeti .NET 8 / Avalonia 11.3 / LibVLC verziókat megtartottam.
Az egyetlen új NuGet-csomag az AngleSharp 1.11.4 (HTML DOM parser).
.NET SDK és NuGet elérés szükséges; a ZIP csak forráskód, nem kész EXE.

## A backbone

```text
WallpaperBrowserWindow             [Avalonia UI, tálcáról]
  WallpaperBrowserViewModel        [találati lista, lapozási kurzor, előnézet]
    WallpaperSourceManager         [párhuzamos keresés, hibák izolálása]
       IWallpaperSource
          MoeWallsSource
          MotionBgsSource
       WallpaperHttpClient         [közvetlen HTTPS]
    WallpaperDownloader           [stream → .part → ellenőrzés → végleges MP4]
      MainWindowViewModel.RefreshMediaLibrary
      MainWindowViewModel.ShowDownloadedWallpaper
```

A lapozás forrásonkénti URL-lel történik, nem feltételez közös page=2
paramétert. Az ismételt azonosítók nem jelennek meg újra. A sikertelen
forrás újrapróbálható a További találatok gombbal; a másik oldal találatai
megmaradnak. Egyszerre egy felhasználói művelet fut; a Mégse gomb leállítja.

A thumbnail csak a találati oldalról olvasott URL alapján töltődik le
memóriába, legfeljebb három egyidejű képkéréssel és 25 másodperces
összkerettel oldalanként. Nem indul videóletöltés böngészéskor.

A letöltő ellenőrzi a HTTPS hostot és átirányításokat, limitálja a fájlméretet
(1 GB), ellenőrzi a MIME típust és az MP4/WebM konténer első bájtjait,
nem ír felül meglévő fájlt, és normál megszakításkor törli a .part fájlt.
Ez alap formátumellenőrzés, nem teljes videódekódolás vagy malware-vizsgálat.
A forrás URL-je és a minőség a letöltött fájl melletti .source.json fájlba kerül.
Egy váratlan process kill után esetleg maradhat .part, amelyet a diavetítés nem olvas be.

## Forrásadapterek

### MotionBGS

Élő böngészős ellenőrzés: 2026-12-29.
- Keresés: `https://motionbgs.com/search?q=forest`.
- Keresési kártya: `a[href]` benne `span.ttl`, `span.frm`, `img`.
- Következő oldal: a tényleges Next link (például `/tag:forest/2/`).
- Részletes oldal: kártya href.
- Letöltés: a részletes oldalon szereplő `/dl/4k/{id}` és `/dl/hd/{id}` linkek.
- A preview video URL-jét nem használjuk teljes felbontású letöltésként.

### MoeWalls

Élő böngészős ellenőrzés: 2026-12-29.
- Keresés: `https://moewalls.com/?s=forest`.
- Kártya: `#primary article`, `.entry-title a`, `.entry-featured-media img`,
  `.entry-resolutions a`.
- Lapozás: `a.next.page-numbers`, például `/page/2/?s=forest`.
- Részletes oldal: kártya href.
- Letöltési gomb: `#moe-download`, tényleges href vagy `data-url` token.
- A tokenes endpoint: `https://go.moewalls.com/download.php?video={token}`.
  A token meglétét élőben ellenőriztem, az endpoint sémáját a nyilvános
  harmadik fél által dokumentált integráció megerősíti:
  https://github.com/zwmmm/flowall-api
  A tényleges MP4 válasz és esetleges további átirányítás nem volt végigtesztelve.

Mindkét oldal HTML-felülete változhat. Nem hivatalos API-k; a pontos
szelektorok külön adapterben vannak. A kliens nem kerül meg CAPTCHA-t,
hozzáférési korlátokat vagy nem engedélyezett átirányításokat.
A felhasználó maga indítja a letöltést, a fájl csak a saját számítógépére kerül.

## Új oldal hozzáadása

1. Hozz létre egy osztályt a Services/WallpaperSources/Sources alatt,
   amely implementálja az IWallpaperSource interfészt.
2. Add meg a stabil Id-t, Name-et, HomeUri-t és a saját ellenőrzött
   AllowedDomains listát (csak az oldal és tényleges CDN-je).
3. BuildSearchUri: URL-encode-old a keresőszöveget.
4. SearchAsync: GetHtmlAsync vagy az oldal tényleges API-ja, majd a
   WallpaperItem modellek és az oldal saját következő linkje.
5. GetDownloadOptionsAsync: a kiválasztott wallpaper eredeti
   letöltési lehetőségeinek feloldása. Ne adj vissza előnézeti videót
   eredeti fájlként.
6. Regisztráld az új adaptert a WallpaperBrowserWindow konstruktorában
   lévő sources tömbben. A kereső és a forrásszűrő automatikusan felveszi.

## Tesztelés

A Tests/WallpaperSources.Tests.csproj külön .NET 8 console projekt, mockolt
HTTP-vel és saját, minimális minta-HTML-lel. Nem tölti le valódi médiát.
A fő Avalonia projekt nem fordítja be a tesztforrásokat.

```powershell
dotnet run --project Tests/WallpaperSources.Tests.csproj
```

A tesztek ellenőrzik a kártya- és minőségfeloldást, lapozást, URL-encodingot,
forráshiba izolálását, domainkorlátozást, átirányításokat, lokális fájlmentést,
fájlnévütközés elkerülését és hibás HTML-válasz elutasítását.

A jelenlegi átadási környezetben nincs .NET SDK, Windows vagy natív VLC,
ezért a C# build, a fixture-tesztek futtatása és a Windowsos UI/lejátszás
nem volt végrehajtható. Az XML-fájlokat és az XAML eseménykezelőket
statikusan ellenőriztem, a forrásoldalak keresési és részletes HTML-jét
élő böngészővel ellenőriztem. Elsőként Windows alatt futtasd a restore/buildet,
az offline teszteket, majd próbálj ki egy saját használatra engedélyezett
letöltést mindkét oldalról.
