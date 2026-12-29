# WallpaperThing v2.4.0 – DesktopHut és hálózati védelem

Ez a csomag a meglévő WallpaperThing v2.3.0 online böngészőjéhez készült.
A korábbi DesktopHut + Pixabay csomagot NEM kell telepíteni. Nincs benne
Pixabay adapter, API-kulcs, fiók, új NuGet-csomag vagy szerver.

## Telepítés

1. A repód gyökerében készíts commitot vagy biztonsági másolatot a jelenlegi
   állapotról. Csomagold ezt a ZIP-et a repository gyökérmappájába,
   pl. C:\GitHubPulled\WallpaperThing. A ZIP-ben a WallpaperEngine/
   könyvtár a meglévő azonos nevű könyvtárba illeszkedik.
2. Csak az online forrásrendszer és az online böngésző módosított fájljai,
   valamint az offline tesztek kerülnek felülírásra. Ha bármelyik érintett
   fájlt saját magad is módosítottad, előtte nézd át a git diff-et, és
   szükség esetén egyesítsd a változtatásokat.
3. A projekthez tartozó csproj fájlt szándékosan nem írja felül a csomag,
   mert a nálad lévő 2.3.0-s verzió eltérhet a korábbi feltöltött alapverziótól.
   A WallpaperEngine/WallpaperEngine.csproj meglévő verzióértékeit állítsd át:

       <Version>2.4.0</Version>
       <AssemblyVersion>2.4.0.0</AssemblyVersion>
       <FileVersion>2.4.0.0</FileVersion>

4. Fordítás:

       dotnet build WallpaperEngine\WallpaperEngine.csproj -c Release

5. Offline teszt (nem kapcsolódik külső weboldalhoz):

       dotnet run --project WallpaperEngine\Tests\WallpaperSources.Tests.csproj

6. Egyetlen EXE:

       dotnet publish WallpaperEngine\WallpaperEngine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish

## Működés

- MoeWalls és MotionBGS alapból bekapcsolva marad; DesktopHut bekerül a
  regisztrációba, de alapból kikapcsolt, mert a nyilvános integrációhoz
  előzetesen érdemes az üzemeltetővel tisztázni a feltételeket.
- Online hátterek → Források és felhasználási feltételek alatt kapcsolhatók
  a források és megnyithatók a hivatalos szabályzatok. MotionBGS-hez nincs
  megtalált külön ÁSZF, ezért az adatvédelmi és DMCA-oldal szerepel.
- A kapcsolók a %APPDATA%\WallpaperThing\online-sources.json fájlba kerülnek.
  A korábbi settings.json és a lejátszás beállításai változatlanok.
- Minden aktív forrás keresése csak a Keresés / További találatok gomb
  megnyomására indul. Egy kikapcsolás törli az aktuális találatokat,
  kurzorokat és kiválasztást, de nem indít automatikus keresést.
- Alapérték: legalább 1 másodperc a hálózati kérések indítása között,
  forrásonként. A keresés, részletoldal, előnézet, videó és átirányítás
  ugyanazt a forráslimitet használja. A különböző oldalak párhuzamosan
  működhetnek. Egy forrásnál a válaszfejlécek megérkezéséig a kapu zárt.
- Keresési oldalak: 10 perces, legfeljebb 128 oldalas és összesen 10 000
  találatos memóriacache. Keresési hibák nem kerülnek cache-be.
- Előnézeti képek: 10 perc, maximum 128 elem / legfeljebb 16 MiB nyers
  képadat. A dekódolt UI-képek nem számítanak bele ebbe a keretbe.
- A cache nincs lemezen, app újraindításakor elveszik. Nincs teljes katalógus
  letöltése, tömeges média-letöltés vagy automatikus háttérkeresés.
- HTTP 403: nincs újrapróbálkozás. Az adott forrás és a hozzá tartozó CDN
  minden további hálózati kérése blokkolt a futó alkalmazás munkamenetében.
- HTTP 429: a Retry-After másodperc- és HTTP-dátumformátumát is figyelembe
  veszi. Hiányzó/lejárt/0 értéknél 60 másodperces várakozás.
  Utána sem indul automatikus retry, csak felhasználó által indított kérés.
  A korlátozás az online ablak bezárása és újranyitása után is megmarad,
  amíg az alkalmazás fut; teljes processz-újraindításkor a memóriában
  tárolt hálózati tiltások és cooldownok elvesznek. Ne indítsd újra az
  alkalmazást a forrás által megszabott várakozási idő megkerülésére.
- A cache-ben már meglévő metaadatok megjelenhetnek hálózati tiltás közben;
  új hálózati kérés nem megy ki az érintett szolgáltatóhoz.
- A 403/429 okot a felület kiírja. A másik két forrás használható marad.
- Az eredeti downloader továbbra is HTTPS- és domain-ellenőrzéssel,
  1 GB-os méretlimittel és .part fájlkezeléssel dolgozik.
- DesktopHut: HTML keresés, kártyák, lapozás, eredeti MP4/WebM link.
  WEB/Scene, ZIP és preview videó nem letölthető eredeti háttérként.

## Források bővítése

Az IWallpaperSource interfészhez két opcionális tulajdonság került:
EnabledByDefault (alapból false) és PolicyLinks (ellenőrzött HTTPS URL-ek).
A WallpaperSourceRegistry.Create(http) listájába regisztráld az adaptert.
Az AllowedDomains első eleme legyen a forrás elsődleges gyökérdomainje:
a rate-limit, a tiltások és az előnézeti cache ezt használják a CDN-ekkel közös
kulcsként. Az adapterek mindig a WallpaperHttpClient-et használják a kérésekhez.
A további források is automatikusan megkapják a közös védelmet és kapcsolót.

## Ellenőrzés és korlátok

A DesktopHut kereső és az eredeti letöltési anchor DOM-ját korábban ellenőriztem.
Nem töltöttem le tényleges videófájlokat. A csomagban offline tesztek vannak
403/CDN/átirányítás, 429 (másodperc, dátum, fallback), rate limit, cache/TTL,
forráskapcsolók/mentés és DesktopHut HTML-feldolgozás ellenőrzésére.
A ZIP-et, XML-t és XAML eseménykezelőket statikusan ellenőriztem.
.NET SDK nincs az átadási környezetben, így a build, az offline tesztek és
az Avalonia ablak futtatása nem történt meg. Windows alatt ellenőrizd őket.
Ezek technikai kímélő intézkedések, nem helyettesítik az üzemeltetői engedélyt.

Hivatalos szabályzatok:
- https://moewalls.com/terms-of-service/
- https://motionbgs.com/page/privacy
- https://motionbgs.com/page/dmca
- https://www.desktophut.com/page/terms-of-service
