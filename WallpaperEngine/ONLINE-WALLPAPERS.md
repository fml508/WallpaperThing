# WallpaperThing – online háttérkép-források

**Online forrásrendszer:** v2.4.0 (alkalmazásverzió: 2.5.0.0). A v2.4.1 a lejátszási átmeneteket javítja, az online rendszert nem módosítja.

Az online háttérkép-böngésző a v2.3.0-ban jelent meg. A v2.4.0 három
forrásadaptert, forrásonkénti beállításokat, közös hálózati védelmet és
optimalizált előnézetbetöltést tartalmaz. Ez a dokumentum a rendszer
felépítését, használatát, bővítését és tesztelését ismerteti.

A program saját Avalonia/LibVLC lejátszót használ. A keresés és a
felhasználó által indított letöltés közvetlenül a kiválasztott weboldalról
történik; nincs központi tartalomszerver, Steam-, Wallpaper Engine-,
API-kulcs- vagy fiókfüggőség.

## Futtatás Windows alatt

A projekt .NET 8, Avalonia 11.3 és LibVLCSharp alapú. A HTML-feldolgozást
az AngleSharp 1.11.4 végzi. Fejlesztéshez .NET SDK és NuGet-hozzáférés
szükséges.

A repository gyökérmappájából:

```powershell
dotnet restore WallpaperEngine\WallpaperEngine.csproj
dotnet build WallpaperEngine\WallpaperEngine.csproj -c Release
dotnet run --project WallpaperEngine\WallpaperEngine.csproj -p:PlatformTarget=x64
```

A projektmappa és a csproj neve továbbra is WallpaperEngine. A termék neve
WallpaperThing; a kiadott EXE neve az AssemblyName átállítása után
WallpaperThing.exe. A hordozható, single-file kiadás elkészítését és a
LibVLC beágyazását a repository README-je ismerteti. Fejlesztői buildnél
a VideoLAN.LibVLC.Windows NuGet-csomag szolgál tartalék megoldásként,
ha a beágyazandó libvlc.zip nincs jelen.

### Használat

1. Jobb kattintás a tálcaikonon → **Online hátterek**.
2. A **Források és felhasználási feltételek** részben válaszd ki az
   aktív forrásokat, és tekintsd meg a szabályzataikat.
3. Írj be például `forest`-öt, válaszd a **Minden aktív forrás** opciót
   vagy valamelyik konkrét forrást, és indítsd el a keresést.
   Üres keresővel az adott forrás alapértelmezett listája nyílik meg.
4. A **További találatok** gombbal folytatható a lapozás.
5. Válassz egy találatot → **Letöltési lehetőségek** → minőség →
   **Letöltés a médiamappába**.
6. A videó a Beállításokban megadott médiamappába kerül, és a
   diavetítés fájllistája frissül. A **Beállítás háttérnek** gomb
   azonnal kiválasztja a letöltött háttérképet.
7. Az **Eredeti oldal megnyitása** gombbal a böngészőben is elérhető
   a háttérkép adatlapja; ez akkor is hasznos, ha a letöltés nem
   támogatott vagy az oldal szerkezete megváltozott.

A keresés, lapozás és letöltés felhasználói művelethez kötött.
A **Mégse** gombbal megszakítható az aktuális művelet.

## A backbone – architektúra

```text
WallpaperBrowserWindow                [Avalonia UI, tálcáról]
  WallpaperBrowserViewModel           [találatok, lapozás, letöltési állapot]
    SourcePreferences                 [forrásonkénti kapcsolók]
    WallpaperSourceRegistry           [adapterek regisztrációja]
    WallpaperSourceManager            [párhuzamos keresés, izolált hibák]
      IWallpaperSource
        MoeWallsSource
        MotionBgsSource
        DesktopHutSource
      TimedCache                      [keresési oldalak]
    WallpaperHttpClient               [közvetlen HTTPS, domainellenőrzés]
      SourceRequestPolicy             [közös forráslimitek, 403/429]
      Előnézeti cache                 [memória + helyi lemez]
    WallpaperDownloader               [stream → .part → ellenőrzés → fájl]
      MainWindowViewModel.RefreshMediaLibrary
      MainWindowViewModel.ShowDownloadedWallpaper
```

A forrásspecifikus URL-eket, HTML-szelektorokat és letöltési linkek
feloldását az adapterek kezelik. A UI és a letöltő nem tartalmaz
weboldal-specifikus keresési logikát.

A lapozás forrásonkénti URL-lel történik, nem feltételez közös page=2
paramétert. Egy forráson belül az ismétlődő azonosítók kiszűrhetők.
Egy szolgáltató hibája nem törli a többi szolgáltató eredményeit.
Az új hálózati próbálkozás felhasználói művelethez és a közös kérési
szabályokhoz kötött.

## Támogatott források

| Forrás | Azonosító | Alapértelmezett állapot |
| --- | --- | --- |
| [MoeWalls](https://moewalls.com/) | moewalls | Bekapcsolva |
| [MotionBGS](https://motionbgs.com/) | motionbgs | Bekapcsolva |
| [DesktopHut](https://www.desktophut.com/) | desktophut | Kikapcsolva |

A választás a `%APPDATA%\WallpaperThing\online-sources.json` fájlban
marad meg. A diavetítés settings.json fájlja különálló. Kikapcsolt
forrásból a kereső nem szolgál ki régi cache-elt találatokat sem, és
nem indít új keresési kérést. A forrásváltás nem indít magától keresést.

### MotionBGS – MotionBgsSource

- Keresés: `https://motionbgs.com/search?q=forest`.
- Üres keresés: `/4k/`.
- Keresési kártya: `a[href]`, benne `span.ttl`, `span.frm`, `img`.
- Lapozás: a tényleges Next vagy rel=next link.
- Részletes oldal: a találati kártya href attribútuma.
- Minőség: az adatlapon szereplő `/dl/4k/{id}` és `/dl/hd/{id}`
  letöltési linkek, ha elérhetők.
- A preview video URL-je nem használható eredeti letöltésként.

Szabályzatok:
[Privacy Policy](https://motionbgs.com/page/privacy),
[DMCA](https://motionbgs.com/page/dmca).
Külön nyilvános ÁSZF-et a korábbi felmérés során nem találtunk.

### MoeWalls – MoeWallsSource

- Keresés: `https://moewalls.com/?s=forest`.
- Üres keresés: a kezdőoldal.
- Kártya: `#primary article, article.g1-card`, cím: `.entry-title a[href]`,
  előnézet: `.entry-featured-media img`, felbontás: `.entry-resolutions a`.
- Lapozás: `a.next.page-numbers, a[rel=next]`.
- Részletes oldal: a találati kártya href attribútuma.
- Letöltési gomb: `#moe-download`, elsőként ellenőrzött href,
  ennek hiányában az oldalon található `data-url` token.
- A tokenes végpont a meglévő adapterben:
  `https://go.moewalls.com/download.php?video={token}`.

Szabályzatok:
[Terms of Service](https://moewalls.com/terms-of-service/),
[Disclaimer](https://moewalls.com/disclaimer/),
[Privacy Policy](https://moewalls.com/privacy-policy/).

### DesktopHut – DesktopHutSource (v2.4.0)

- Keresés: `https://www.desktophut.com/search/forest`.
- Üres keresés: `/search`.
- Kártya: `a.wallpaper-card[href]`, cím: `.card-title`,
  felbontás: `.badge-res`, előnézet: `img`.
- Lapozás: az oldalon szereplő Next link, azonos keresési útvonalon.
- A találati kártyák felbontása alapján kiszűri a nem támogatott
  WEB/Scene elemeket. Üres keresési eredményhez megjelenített
  ajánlások nem számítanak valós találatnak.
- Letöltési gomb: `a#primaryDownloadBtn[href]`.
- Csak az eredeti MP4 vagy WebM linket fogadja el.
  ZIP, futtatható fájl és előnézeti videó nem támogatott.
- Alapértelmezetten kikapcsolt, külön engedélyezhető forrás.

Szabályzatok:
[Terms of Service](https://www.desktophut.com/page/terms-of-service),
[Copyright Policy](https://www.desktophut.com/page/copyright-policy),
[Privacy Policy](https://www.desktophut.com/page/privacy-policy).

A DesktopHut korlátozza a normál személyes használaton túli automatizált
adatkinyerést és tömeges letöltést. Az opt-in kapcsoló nem helyettesíti
az esetleg szükséges üzemeltetői engedélyt.

### Az adapterek korlátai

A fenti URL-ek és szelektorok a 2.4.0-hoz fejlesztett adapterek
implementációját dokumentálják, nem hivatalos, garantált API-szerződéseket.
A honlapok változása esetén az adott adaptert módosítani kell.
A rendszer nem kerül meg CAPTCHA-t, hozzáférési tiltást vagy
nem engedélyezett átirányítást. Pixabay nincs a támogatott források között.

## Hálózati védelem (v2.4.0)

A WallpaperHttpClient a közös SourceRequestPolicy segítségével szabályozza
a kéréseket. A forrás elsődleges domainje a szabályozás közös kulcsa,
így az engedélyezett aldomainre, CDN-re vagy átirányításra irányuló
kérések nem kapnak külön, megkerülhető limitet.

| Mechanizmus | Működés |
| --- | --- |
| Normál kérések | Legalább 1000 ms a kérések indítása között, forrásonként |
| Egymást követő előnézeti kérések | Legalább 300 ms |
| Vegyes normál/előnézeti kérések | A szigorúbb minimum alkalmazása |
| HTTP 403 | Az érintett szolgáltató hálózati tiltása az alkalmazás munkamenetében |
| HTTP 429 | Retry-After (másodperc vagy HTTP-dátum); hiányzó/érvénytelen értéknél 60 másodperc |
| Adaptív lassítás | 429 után hosszabb kérésköz |
| Újrapróbálkozás | Nincs automatikus retry |
| Egyedi előnézeti kérés időkorlátja | 30 másodperc |

Az alkalmazás futása közben a böngészőablak bezárása és újranyitása
nem nullázza a forrás tiltását. A 429 várakozás lejártával is csak
felhasználó által kezdeményezett művelet indíthat új kérést.
Ne indítsd újra a programot a szolgáltató által elrendelt várakozás
megkerülésére. A többi forrás továbbra is önállóan működhet.

## Cache és előnézet-optimalizálás (v2.4.0)

| Cache | Élettartam | Kapacitás |
| --- | --- | --- |
| Keresési eredmény, memória | 10 perc | 128 oldal / 10 000 találat |
| Előnézeti képadat, memória | 10 perc | 128 elem / 16 MiB |
| Előnézeti képadat, lemez | 24 óra | 512 elem / 64 MiB |

A keresési cache forrásazonosító és oldal-URL alapján működik.
Sikertelen keresés nem kerül a cache-be. A lemezes előnézeti cache
helye: `%LOCALAPPDATA%\WallpaperThing\Cache\Thumbnails`.
A lemezes cache újraindítás után is felhasználható. Lejárat és
kapacitáshiány esetén a régi bejegyzések eltávolíthatók.

- A látható találatok és a közeli sorok elsőbbséget élveznek.
- Maximum három egyidejű előnézeti betöltés, forrásonként legfeljebb egy.
- A már nem szükséges előnézeti műveletek megszakíthatók.
- A felhasználói keresés, részletlekérés és letöltés prioritást kap.
- A korábbi, teljes oldalt érintő 25 másodperces összidőkorlát megszűnt.
- Érvénytelen képszignatúra nem kerül a lemezes cache-be; dekódolási
  hiba esetén az érintett memória- és lemezbejegyzés érvényteleníthető.
- A felületen tárolt dekódolt képek kezelése külön történik a nyers
  képadat-cache méretkorlátjától.

Az előnézetek lazy loadingja nem azonos a teljes találati lista
UI-virtualizálásával. A hiányzó vagy tiltott képek továbbra is
megjelenhetnek előnézet nélkül. Böngészéskor nem indul eredeti
háttérvideó-letöltés.

## Letöltés, helyi fájlok és biztonság

A WallpaperDownloader ellenőrzi a HTTPS hostot és átirányításokat,
korlátozza a fájlméretet (1 GB), ellenőrzi a MIME típust és az MP4/WebM
konténer első bájtjait. A hálózati stream először .part fájlba kerül.
Sikeres ellenőrzés után jön létre a végleges médiafájl, meglévő fájl
felülírása nélkül. Normál megszakítás vagy hiba esetén a részleges fájl
törlődik. Váratlan process kill után maradhat .part, amelyet a diavetítés
nem olvas be.

A formátumellenőrzés nem teljes videódekódolás és nem
kártevővizsgálat. Az eredeti URL, a forrás, cím, minőség és letöltési idő
a médiafájl mellé helyezett .source.json fájlba kerül. Ezt helyben a
WallpaperThing hozza létre; törlése nem akadályozza a háttér lejátszását.

## Új oldal hozzáadása

1. Ellenőrizd a szolgáltató szabályzatait és a szükséges engedélyeket.
   Egy nyilvános HTML-oldal nem jelent automatikusan integrációs engedélyt.
2. Hozz létre egy adaptert a
   `WallpaperEngine/Services/WallpaperSources/Sources/` mappában,
   amely implementálja az IWallpaperSource interfészt.
3. Add meg a stabil, egyedi Id-t, Name-et, HomeUri-t, AllowedDomains
   listát és a PolicyLinks gyűjteményt. Új forrásnál az
   EnabledByDefault legyen false. Az AllowedDomains első eleme
   legyen a szolgáltató elsődleges gyökérdomainje, amelyhez a
   közös kérésszabályozás is kötődik.
4. A BuildSearchUri URL-encode-olja a keresőszöveget.
5. A SearchAsync a közös WallpaperHttpClient segítségével kérje le
   az engedélyezett oldalt, majd adjon vissza WallpaperPage modellt,
   WallpaperItem találatokkal és a valódi következő oldal URL-jével.
   Ismeretlen HTML-szerkezet esetén jelezzen hibát; ne találjon ki URL-t.
6. A GetDownloadOptionsAsync adja vissza a kiválasztott háttér
   eredeti, engedélyezett letöltési lehetőségeit WallpaperDownloadOption
   modellekkel. Ne használj előnézeti videót teljes értékű médiaként.
7. Regisztráld az adaptert a WallpaperSourceRegistry.Create(http)
   metódusban. Ne hozz létre a közös kérési szabályokat megkerülő
   külön HttpClient-et vagy forrásspecifikus retry-rendszert.
8. Adj hozzá offline fixture-teszteket, majd ellenőrizd a kapcsolókat,
   a felhasználási feltételek linkjeit, a lapozást és a hibaágakat.

A registry jelenlegi szerkezete:

```csharp
public static IReadOnlyList<IWallpaperSource> Create(WallpaperHttpClient http) =>
    new IWallpaperSource[]
    {
        new MoeWallsSource(http),
        new MotionBgsSource(http),
        new DesktopHutSource(http)
    };
```

Az új adapter közös regisztrációja biztosítja a forrásszűrőbe
és a megosztott infrastruktúrába történő beillesztését.
A megfelelő domainlista és a közös HttpClient használata továbbra
is az adapter fejlesztőjének feladata.

## Tesztelés

A WallpaperEngine/Tests/WallpaperSources.Tests.csproj külön .NET 8
console projekt. Mockolt HTTP-válaszokat és saját minimális HTML
fixture-öket használ, nem igényel valódi háttérvideó-letöltést.
A fő Avalonia projekt nem fordítja be a tesztforrásokat.

Futtatás a repository gyökérmappájából:

```powershell
dotnet run --project WallpaperEngine\Tests\WallpaperSources.Tests.csproj
```

A v2.4.0 tesztelése során a Windows alatt futtatott tesztek eredménye:

| Tesztcsoport | Eredmény |
| --- | ---: |
| Eredeti adapterek, lapozás és letöltési ellenőrzések | 14/14 PASS |
| DesktopHut, hálózati védelem és forrásbeállítások (V240Checks) | 23/23 PASS |
| Cache és előnézet-optimalizálás (PreviewOptimizationChecks) | 12/12 PASS |
| **Összesen** | **49/49 PASS** |

A tesztek kiterjednek az URL-encodingra, kártyákra, eredeti minőségi
linkekre, hibás HTML-re, duplikációkra, domain- és átirányításvédelemre,
fájlütközésre, részleges fájlok törlésére, 403/429 válaszokra,
cache-lejáratra és kapacitásra, forráspreferenciákra, adaptív limitre
és megszakításra.

A test projekt és a tesztforrások maradjanak a repositoryban.
A generált bin/, obj/ és TestResults/ mappákat nem kell commitolni.

### Manuális ellenőrzés

- Keresés mindegyik engedélyezett forrásból, üres keresés, lapozás.
- Forrás kikapcsolása, új keresés, alkalmazás újranyitása.
- Nagy találati lista görgetése, ismételt keresés, cache újrafelhasználása.
- Letöltés és megszakítás, eredeti oldal megnyitása.
- Engedélyezett média beállítása háttérként, diavetítés és többmonitoros működés.

A fejlesztő Windows alatt már sikeresen tesztelte az online böngészőt,
a DesktopHut letöltést és a WallpaperThing lejátszását. Az offline
tesztek nem ellenőrzik az aktuális élő weboldalak minden változatát
vagy a teljes Windowsos UI működését. Hibakereséshez:
`%APPDATA%\WallpaperThing\log.txt`.

## Felhasználási feltételek és adatvédelem

A WallpaperThing nem tárol központilag és nem terjeszt háttérképeket.
A letöltött média és az előnézeti lemezes cache a felhasználó saját
gépén található. Az online keresés során a kiválasztott szolgáltatóhoz
közvetlen hálózati kérés érkezik; az oldal saját adatkezelési
feltételei alkalmazandók.

A forrásokhoz tartozó jogok és szabályzatok változhatnak. A
rate limiting, cache, forráskapcsolók és közvetlen letöltés a
felesleges hálózati terhelést és a központi újraterjesztést csökkentik,
de önmagukban nem teremtenek jogi engedélyt a katalógus automatizált
feldolgozására. A szükséges üzemeltetői engedélyeket be kell szerezni,
és a források vagy jogosultak korlátozásait tiszteletben kell tartani.

A WallpaperThing független, nyílt forráskódú projekt; nem állítja,
hogy a felsorolt weboldalak vagy a Wallpaper Engine jóváhagyták,
támogatják vagy üzemeltetik.
