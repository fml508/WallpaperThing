# WallpaperThing
*Wall & Paper*

[English](README.md) | **Magyar**

## Háttérképkezelő program

A program képeket és videókat állít be asztali háttérként, és a megadott időközönként váltogatja őket. Többplatformos fejlesztőeszközökkel készült, de jelenleg **kizárólag Windowson** fut.

**Jelenlegi fejlesztési verzió:** v3.0.0 (Windows EXE-verzió: 3.0.0.0)

### Egyablakos kezelőfelület

A tálcaikon menüjében a **WallpaperThing** a kezdőlapot nyitja. A többi parancs ugyanabban az ablakban a megfelelő oldalra vált. A kezelőfelület külön folyamatban fut. Az ablak bezárása után a háttér tovább működik.

A **Ctrl + 1–6** sorrendben a kezdőlapot, a helyi médiatárat, az online háttereket, az effekteket, a teljesítményt és a beállításokat nyitja. Kis ablakban felül válthatsz oldalt. A **Ctrl + F** a helyi fájlnevek között keres. A kijelölt média a következő ütemezett váltásig jelenik meg, a lejátszási szabályok figyelembevételével.

Az effekteket két mintaképpel próbálhatod ki. Az Effektek és a Beállítások közös tervezetet használ. A Mentés és alkalmazás mindkét oldal változtatásait menti, a Mégse mindkettőt elveti. A világos, sötét és rendszerkövető téma, valamint a magyar és angol felület a Beállításokban választható. Egyes állapotüzenetek és a tálca menüje magyarul maradnak.

### Terhelés és alkalmazásszabályok

A Beállításokban a **Profil szerint** lehetőség az automatikus profilnál kapcsolja be a figyelést. Tartós terhelés, alacsony szabad RAM vagy akkumulátoros üzem esetén szünetel az előtöltés és a videós átmenetek felbontása legfeljebb 720p. A gyorsítótár kerete memóriahiánynál lépcsőzetesen csökken, majd helyreáll. A korábbi vészvédelem mindig működik.

Válassz futó programot vagy EXE-fájlt, állítsd be a műveletet, add hozzá a listához, majd ments. A szabály az azonos nevű programokra vonatkozik. Az előtérben lévő ablakra felülírja az általános és a teljes képernyős műveletet. A többi ablak, a kijelző alvása, a kézi szünet és a hang szabálya érvényben marad. A keret felezése közös minden kijelzőn. A Windows Direct3D-jelzése kiegészíti az ablakméret szerinti felismerést.

### Videódekódolás

A Beállítások → Lejátszás alatt hagyd az **Automatikus** módot, ha jól működik a videó. A **Hardveres** mód a D3D11VA, majd a DXVA2 gyorsítást részesíti előnyben. Hibás vagy fekete képnél próbáld a **Szoftveres** módot. A CPU-terhelés nőhet. A beállítás a mentéssel érvényesül, az aktuális videó újraindulhat. Az átmeneti képkocka külön készül.

A részletes diagnosztika a kért mód mellett az utolsó hardveres VLC-jelzést is mutatja az összes kijelzőre együtt. Ez korábbi videóhoz is tartozhat. A GPU-számlálók a folyamathoz tartoznak, hiányzó adatnál gondolatjel látható. A megosztott GPU-memóriát ne add hozzá a RAM-hoz.

### Első lépések

Új telepítésnél válaszd ki a háttérképek mappáját, majd mentsd a beállításokat. Az **Automatikus** mód induláskor az összes és szabad memória, a processzorszálak, a kijelzők száma és magassága, valamint a Windows energiaellátási adatai alapján választ profilt. A helyi becslés nem küld adatot, és nem futtat grafikus sebességtesztet. A mappafelmérés a kiválasztott mappa fájlneveit és méreteit nézi. Az **Új felmérés** frissíti a javaslatot.

| Profil | Gyorsítótár | Videós átmenet |
|---|---|---|
| Energiatakarékos | Ki | Azonnali váltás |
| Kiegyensúlyozott | Automatikus méret | Legfeljebb 1080p |
| Teljesítmény | Automatikus méret | Legfeljebb 720p |
| Maximális képminőség | Automatikus méret | Legfeljebb 2160p, automatikusan kiválasztva QHD kijelzőn legfeljebb 1440p |
| Egyéni | Kézi vagy automatikus méret | Szabadon választható, ideiglenes PNG mód is |

Frissítéskor a korábbi beállítások az **Egyéni** profilban maradnak meg. Ha a programra bíznád a választást, válts **Automatikus** módra. A rögzített profil újraindítás után is megmarad. Egy memória- vagy képkockabeállítás kézi módosítása **Egyéni** profilra vált. A Mentés alkalmazza a változásokat, a Mégse megtartja a korábbi értékeket. A felbontás csak az áttűnést érinti. A profil megőrzi a mappát, a váltás gyakoriságát, az effekteket, a hangot és az alkalmazásszabályokat.

A beállításokhoz kattints jobb gombbal a tálcaikonra. Az előtérszabály kihagyja a felismert értesítési paneleket és menüiket. A teljes képernyőre, a nagy méretű ablakokra, a hangra és a kijelzőre vonatkozó szabályok továbbra is működnek. A teljesítményablakban először összefoglalót látsz. Az összes számlálót a **Részletes diagnosztika** alatt találod.

### Funkciók (v3.0.0)

Memória módban a bejövő képkocka a lejátszás előtt készül el. A 4 MiB-os nyugalmi korlát csak a képkockák átmeneti pufferére vonatkozik. A médiagyorsítótár külön keretet használ.

- A beállítások, az online hátterek és a diagnosztika közös, igény szerint induló folyamatban nyílnak meg ugyanabból az EXE-ből. Az utolsó ablak bezárása és a folyamatban lévő műveletek lezárása után ez a folyamat kilép. A lejátszás, a tálcaikon és a médiagyorsítótár a főfolyamatban marad.
- A két folyamat az aktuális felhasználóra korlátozott helyi csatornán kommunikál. Az online források várakozási ideje újranyitáskor is érvényes. A diagnosztika külön jelzi a lejátszó és a felület memóriahasználatát.
- Új teszt ellenőrzi két folyamatban az ablakok megnyitását és bezárását.

Amíg nyitva van egy kezelőablak, két WallpaperThing folyamat látható. Mindkettő használ memóriát, egyes lapokon osztozhatnak. Az ablakok bezárásával a háttér tovább fut. A tálcamenü Kilépés parancsa mindkét folyamatot leállítja.

`dotnet run --project Tests/WallpaperPanels.Tests -c Release`

- Ha a gyűjtemény nem fér el, a cache a kisebb fájlokat részesíti előnyben. A többit a program közvetlenül nyitja meg. A következő háttér előtöltése a háttérben fut. Az előtöltés külön számlálót kapott, a találati arány csak a cache-ben keresett elemekre vonatkozik. A 8 MiB-nál nagyobb fájl lejátszásához nem kell megvárni a teljes cache-betöltést.
- Az ajánlás 10% ráhagyással, 64 MiB-os lépésekben számol, legalább 128 MiB és legfeljebb 8 GiB közötti kerettel, a szabad memória negyedéig. 1 GiB-nál kevesebb szabad RAM esetén az ajánlás nulla. A mentett keret újraszámításához mentsd újra az automatikus beállítást.
- A natív RAM-cache ürítésekor a használaton kívüli blokkok azonnal felszabadulnak. A nyitott fájlok adatai az utolsó olvasó bezárásáig megmaradnak. A beállított korlát a tárolt médiaadatokra vonatkozik. A diagnosztika külön jelzi a teljes és privát munkakészletet, a privát lekötést és a .NET-halom töredezettségét. Az utolsó GC adatai eltérhetnek az aktuális becsléstől.
- **Háttértár-optimalizálás:** opcionális, közös, méretkorlátos RAM-cache a tömörített médiafájlokhoz, mappaméret és elérhető RAM szerinti ajánlás, kísérleti memóriaalapú videóképkocka-kérés közvetlen váltás tartalék megoldással, választható PNG-kompatibilitási mód, képkockafelbontás és élő logikai I/O/cache diagnosztika.

**Háttérképek**
- **Képek:** `.jpg`, `.jpeg`, `.png`, `.bmp`, `.webp` (kis- és nagybetűtől függetlenül)
- **Videók:** `.mp4`, `.mkv`, `.webm`, `.mov`, `.avi`, `.wmv`, `.m4v`, `.gif`; alapértelmezetten ismételve és némítva
- **Képek és videók közötti átmenetek:** nincs, 19 effekt (többek között áttűnés, csúsztatás, 3D-forgatás, nagyítás, felfedés, átfordulás, kocka, kör alakú felfedés, pixelesedés, elmosódás és Glitch), vagy véletlenszerű. Állítható időtartam (100–3000 ms), irány az irányfüggő effekteknél és a véletlenszerű effektlista. A videós effektek röviden kimerevített képkockákat használnak; ha a képkocka nem érhető el, közvetlen váltás történik. A kocka/átfordulás 2D vetítés.
- **Egyéni mappa**, **váltási időköz** (1 másodperctől 24 óráig) és **véletlenszerű sorrend**

**Monitorok**
- Háttérkép minden csatlakoztatott kijelzőn, azonos vagy **monitoronként eltérő háttérrel**
- Követi a monitorok, felbontás és kijelzőméretezés változásait
- Több monitor esetén csak egy ablak játszik le hangot, elkerülve a visszhangot

**Lejátszási viselkedés (v2.2.0-tól)**

Beállítható, hogyan viselkedjen a háttér az alábbi helyzetekben:

| Helyzet | Alapértelmezett művelet |
| --- | --- |
| Másik alkalmazás előtérben | Leállítás |
| Másik alkalmazás teljes méretben | Leállítás |
| Másik alkalmazás teljes képernyőn | Leállítás és azonnali ürítés |
| Másik alkalmazás hangot játszik le | Némítás |
| Kijelző alvó állapotban | Leállítás és azonnali ürítés |

- Az egyidejű szabályok sorrendje a legerősebbtől kezdve **Leállítás és azonnali ürítés**, **Leállítás**, **Szünet**, **Némítás**, **Fut tovább**. Hangra csak a futás és némítás választható. Alvó kijelzőnél a némítás nem választható.
- A **Gyorsítótár leállításkor** a Játék, más alkalmazások és alvó mód csoportban található. Az automatikus beállítás öt percig őrzi a betöltött fájlokat. A visszatérés megszakítja a visszaszámlálást. Választhatsz azonnali, 1, 5, 15 vagy 30 perces ürítést, illetve időkorlát nélküli megtartást is.
- Az azonnali ürítést kérő szabály felülírja a várakozást, amint minden kijelzőn leállt a háttér. Ekkor az előtöltés is megáll. A gyorsítótár ürítése nem töröl fájlokat a lemezről.
- A program 10 másodpercenként ellenőrzi a szabad RAM-ot. 1 GiB alatt a legrégebben használt, szabad elemekből a tár aktív tartalmának nagyjából negyedét engedi el, ha lehet. 512 MiB alatt az egész tárat üríti, a foglalt adatokat az utolsó olvasó zárásakor engedi el. Az új feltöltéshez ilyenkor legalább 1280 MiB szabad RAM kell. Ez minden megőrzési módra érvényes.
- A régi beállításokból a teljes képernyős és alvó kijelzős leállítás azonnali ürítést kap. Az előtér és a teljes méret korábbi leállítása az automatikus várakozást használja. A többi érvényes választás megmarad. A profilváltás nem írja felül ezeket a szabályokat.
- A program az állóképek közepét a kijelzőhöz igazítja. A kis képet az ablak nagyítja fel. Egy dekódolt képfelület biztonsági felső határa 96 millió képpont. Ha a dekóder nem tud ez alá kicsinyíteni, a program kihagyja az adott képet.
- A **Leállítás** felszabadítja a videódekódert vagy a kép erőforrásait, és elrejti a háttérképablakot, így az eredeti Windows-háttér látható. Újrainduláskor a videó a korábbi pozíciójáról folytatódik.
- A beállítások alkalmazásakor a jelenlegi háttérkép megmarad, ha a médiamappa nem változik. A lejátszási sorrend is megmarad, kivéve, ha megváltozik a véletlenszerű sorrend beállítása.
- A teljes méretű és teljes képernyős ablakokra vonatkozó szabályok az érintett monitorra vagy az összes monitorra is érvényesek lehetnek.
- A hang rövid, körülbelül három másodperces késleltetés után tér vissza, amikor a többi alkalmazás már nem játszik le hangot.

**Frissítési megjegyzés:** A korábbi előtér- és teljes képernyős jelölőnégyzeteket a v2.2.0-ban műveletválasztók váltották fel. Korábbi verzióról frissítve ellenőrizd és állítsd be ismét ezeket a szabályokat.

**Rendszer**
- **Egyetlen hordozható `.exe`:** önálló, self-contained .NET 8 build beágyazott LibVLC-vel, telepítő nélkül
- A LibVLC az első indításkor a `%LocalAppData%\WallpaperThing\libvlc-<version>` mappába csomagolódik ki; a régi verziók eltávolításra kerülnek
- **Szüneteltetés** a tálcaikon menüjéből és **Indítás a Windowsszal**
- A Windows Intéző újraindítása után helyreáll a háttér
- A beállítások a `%APPDATA%\WallpaperThing\settings.json` fájlba kerülnek, a hibák ugyanitt a `log.txt` fájlba íródnak
- Egyszerre csak egy példány futhat
- Kilépéskor visszaállítja az eredeti Windows-hátteret
- **Windows 11 24H2 támogatás** (`10.0.26100`), helyes képernyőlefedés kijelzőméretezés mellett is

**Online háttérképek (v2.3.0-tól, v2.4.0-ban kibővítve)**
- Élő háttérképek keresése és böngészése a [MoeWalls](https://moewalls.com/), [MotionBGS](https://motionbgs.com/) és [DesktopHut](https://www.desktophut.com/) oldalakról natív Avalonia ablakban
- Párhuzamos keresés az összes aktív forrásban vagy szűrés egyetlen forrásra; üres kereséssel a legfrissebb hátterek böngészése
- Forrásonkénti be- és kikapcsolhatóság, mentett beállítások és hivatkozások a szolgáltatók alkalmazandó feltételeire és szabályzataira; a DesktopHut alapértelmezetten kikapcsolt
- Előnézeti képek, forrásjelölések, lapozás és eredeti forrásoldalak megnyitása
- Igény szerinti előnézetbetöltés (lazy loading) a látható és közeli sorok elsőbbségével, korlátozott párhuzamossággal és megszakítási lehetőséggel
- Rövid életű keresési gyorsítótár és korlátozott méretű helyi előnézeti gyorsítótár az ismétlődő kérések csökkentéséhez és a gyorsabb böngészéshez
- Forrásonkénti kéréskorlátozás, közös védelem a forrás és CDN kéréseihez, valamint HTTP 403 és 429 válaszok tiszteletben tartása
- Elérhető letöltési minőség (például HD vagy 4K) kiválasztása, folyamatjelzéssel és megszakítási lehetőséggel
- Közvetlen letöltés a beállított helyi médiamappába, a diavetítés médiakönyvtárának frissítése és a letöltött videó opcionális azonnali beállítása háttérként
- Független forrásadapterek, elszigetelt keresési hibák és ismétlődő találatok szűrése
- Alapvető letöltés-ellenőrzés, ideiglenes fájlok törlése megszakításkor, helyi `.source.json` metaadatfájlok a letöltött videók mellett
- Nem szükséges központi szerver, tartalmak újrahosztolása, API-kulcs, Steam-fiók vagy Wallpaper Engine telepítése

### Tervezett funkciók (remélhetőleg)
- URL-alapú háttérképek
- További online háttérképforrások és fejlettebb böngészési szűrők
- Közösségi workshop felhasználói feltöltésekhez (jelenleg nincs implementálva)
- Linux-támogatás

## Technológiai háttér
- **Keretrendszer:** Avalonia UI (C# / .NET 8), szoftveres rendereléssel a Windows Intéző újraindításakor szükséges stabilitás érdekében
- **Videólejátszás:** LibVLCSharp (beágyazott `libvlc.zip` erőforrás)
- **Képfeldolgozás:** Az Avalonia beépített bitmapdekódolása háttérszálon
- **Online források:** .NET `HttpClient` és AngleSharp 1.11.4 a HTML-feldolgozáshoz
- **Windows-integráció:** Win32 API (`user32.dll`, `dwmapi.dll`) és a Windows Registry

## Hogyan működik?

A program rétegezési technikával alakítja az asztali hátteret dinamikus felületté, anélkül, hogy zavarná a fájlokat vagy parancsikonokat:

- **Háttérréteg:** Minden csatlakoztatott monitorhoz egy speciális, keret nélküli ablakot hoz létre, amely rejtett háttérrétegként működik.
- **Asztali integráció:** Windows rendszerhívások segítségével (`Services/DesktopHost.cs`) megkeresi az asztali ikonok mögötti `Progman` / `SHELLDLL_DefView` / `WorkerW` hierarchiát, beleértve a Windows 11 24H2 frissített elrendezését.
- **Szülőablakhoz kapcsolás:** Gyermekablakként csatolja magát ehhez a réteghez (`SetParent` + `SetWindowPos`), így az asztali háttér részévé válik.
- **Ablaksorrend kezelése:** Az ablak a `SHELLDLL_DefView` alatt helyezkedik el, így az asztali ikonok láthatók és használhatók maradnak.
- **Lejátszási szabályok:** A `MainWindowViewModel` másodpercenként kétszer ellenőrzi az előtérben, teljes méretben és teljes képernyőn futó ablakok állapotát, majd alkalmazza a beállított prioritási szabályokat. A `Services/ForegroundMonitor.cs`, az `AudioMonitor.cs` és a `DisplayState.cs` biztosítja az ablakok, más alkalmazások hangjának és a kijelző alvó állapotának érzékelését.

## Online háttérkép-böngésző

1. Kattints jobb gombbal a tálcaikonra, és válaszd az **Online hátterek** menüpontot.
2. Írj be egy keresőkifejezést, például `forest`, vagy hagyd üresen a keresőt a böngészéshez.
3. Nyisd le a **Források és felhasználási feltételek** részt a források kezeléséhez vagy szabályzataik megnyitásához. Válaszd az összes aktív forrást vagy egy adott oldalt, és indítsd el a keresést.
4. Válassz ki egy találatot, töltsd be a letöltési lehetőségeket, majd válassz egy elérhető minőséget.
5. Töltsd le a beállított médiamappába, vagy nyisd meg az eredeti forrásoldalt. A letöltés után a videót azonnal beállíthatod háttérként.

### Támogatott források

| Forrás | Alapértelmezetten aktív | Forrás szabályzatai |
| --- | --- | --- |
| [MoeWalls](https://moewalls.com/) | Igen | [Felhasználási feltételek](https://moewalls.com/terms-of-service/) |
| [MotionBGS](https://motionbgs.com/) | Igen | [Adatvédelmi szabályzat](https://motionbgs.com/page/privacy), [DMCA](https://motionbgs.com/page/dmca) |
| [DesktopHut](https://www.desktophut.com/) | Nem | [Felhasználási feltételek](https://www.desktophut.com/page/terms-of-service) |

A DesktopHut az oldalon elérhető eredeti MP4/WebM videók letöltését támogatja, nem a WEB/Scene háttereket, ZIP-archívumokat vagy előnézeti videókat. Külön bekapcsolható forrás; automatizált használat előtt ellenőrizd az üzemeltető feltételeit és szerezd be az esetleg szükséges engedélyt.

### Kérésvédelem és gyorsítótárazás (v2.4.0)
- A forrásbeállítások a `%APPDATA%\WallpaperThing\online-sources.json` fájlba kerülnek. Kikapcsolt forrás nem indíthat kéréseket, és nem adhat vissza régi gyorsítótárazott keresési találatokat sem.
- A forrás és CDN-jének kérései közös szabályozást használnak. A normál kérések (keresés, részletek, letöltések) között legalább 1 másodperc, egymást követő, kizárólag előnézeti képet lekérő kérések között legalább 300 ms telik el. Vegyes kéréseknél a szigorúbb időköz érvényes.
- A HTTP 403 válasz az alkalmazás aktuális munkamenetére letiltja az érintett szolgáltatóhoz irányuló további hálózati kéréseket. A többi szolgáltató elérhető marad.
- HTTP 429 esetén a program betartja a szerver `Retry-After` értékét (másodperc vagy HTTP-dátum), használható érték hiányában legalább 60 másodpercet vár. Automatikus újrapróbálkozás nincs; a későbbi, kifejezetten kezdeményezett kéréseknél adaptív lassítást alkalmaz. Ne indítsd újra az alkalmazást a forrás által megszabott korlátozás megkerülésére.
- A keresési találatok 10 percig maradnak a memóriában, legfeljebb 128 oldal vagy összesen 10 000 találat.
- Az előnézeti képadatok a memóriában és a `%LOCALAPPDATA%\WallpaperThing\Cache\Thumbnails` mappában gyorsítótárazódnak. A lemezes gyorsítótár 24 órás élettartamú, maximum 512 elem vagy 64 MiB.
- Az előnézeti kérések a látható és közeli kártyákat részesítik előnyben, összesen legfeljebb három, szolgáltatónként legfeljebb egy párhuzamos előnézetbetöltéssel. A böngésző megszakítja az elavult előnézeti kéréseket, és a felhasználó által indított katalógus- és letöltési műveleteket részesíti előnyben.
- Az előnézeti hibákat a keresési találatoktól elkülönítve kezeli. Érvénytelen képadat nem marad a gyorsítótárban; a dekódolási hiba érvényteleníti a megfelelő bejegyzéseket. Az előnézetek továbbra is hiányozhatnak, ha a forrás blokkolja a kéréseket vagy a kép nem elérhető.
- A kereséseket és médialetöltéseket a felhasználó indítja; nincs tömeges médialetöltés vagy automatikus háttérben végzett katalógusbejárás.

### Online forrásarchitektúra

A közös `IWallpaperSource` interfész lehetővé teszi új weboldalak hozzáadását a böngésző vagy a letöltő átírása nélkül. A `WallpaperSourceManager` koordinálja a párhuzamos kereséseket, a `WallpaperHttpClient` pedig a közvetlen HTTPS-kéréseket kezeli. Minden adapter a saját weboldalának HTML-jét dolgozza fel, és feloldja annak letöltési lehetőségeit. A forrásregisztráció, a közös kérési szabályok, a forrásbeállítások és a korlátozott gyorsítótárak központosítják a jelenlegi és jövőbeli adapterek hálózati védelmét.

A `WallpaperDownloader` ideiglenes `.part` fájlokba streameli az adatokat, alapvető formátum- és méretellenőrzést végez, majd a kész fájlokat a meglévő fájlok felülírása nélkül menti. A forrásmetaadatok (cím, szolgáltató, eredeti oldal URL-je, minőség, letöltési idő) helyi `.source.json` kísérőfájlban tárolódnak. Ezt maga az alkalmazás hozza létre; törlése nem akadályozza a videó lejátszását.

Az integrációk nyilvános weboldalak HTML-jére épülnek, nem hivatalosan dokumentált API-kra, így a weboldal változásai esetén az adapterek frissítése válhat szükségessé. A megvalósítás és tesztelés részleteit lásd az [online háttérképek fejlesztői dokumentációjában](WallpaperEngine/ONLINE-WALLPAPERS.md).

## Egyetlen futtatható fájl buildelése

1. A `WallpaperEngine\libvlc.zip` nem része a repositorynak. Egyszer készítsd el a NuGet-csomagból (PowerShell, a repository gyökérmappájában):

   ```powershell
   # A beágyazott LibVLC-archívum elkészítése előtt állítsd vissza a csomagokat
   dotnet restore WallpaperEngine\WallpaperEngine.csproj
   Compress-Archive -Path "$env:USERPROFILE\.nuget\packages\videolan.libvlc.windows\3.0.23.1\build\x64\*" -DestinationPath WallpaperEngine\libvlc.zip -Force
   ```

2. Publikáld egyetlen önálló (self-contained) `.exe` fájlként:

   ```cmd
   dotnet publish WallpaperEngine\WallpaperEngine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
   ```

Az önálló futtatható fájl a `.\publish` mappába kerül. Fejlesztői buildnél a projekt a VideoLAN.LibVLC.Windows NuGet-csomagot is használhatja, ha a `libvlc.zip` hiányzik. A hordozható, egyfájlos kiadáshoz tartsd meg a beágyazott archívumot.

## Tálcaikon és beállítások

Az alkalmazás csendben fut a háttérben, hogy ne zavarja az asztali munkát.
- **Tálcaikon:** Az alkalmazás ikonja az óra melletti értesítési területen található. Ha nem látható, ellenőrizd a rejtett ikonok menüjét (a kis felfelé mutató nyilat).
- **Vezérlés:** Jobb kattintás a tálcaikonon:
  - **Következő kép:** azonnali váltás a következő médiafájlra.
  - **Szüneteltetés:** a váltás és a videólejátszás szüneteltetése vagy folytatása.
  - **Beállítások:** mappa, váltási idő, véletlenszerű sorrend, átmenet, monitoronkénti mód, hang, mind az öt helyzet lejátszási szabályai és indítás a Windowsszal.
  - **Online hátterek:** keresés, böngészés és letöltés a támogatott weboldalakról.
  - **Kilépés:** az alkalmazás bezárása és az eredeti Windows-háttér visszaállítása.

A felhasználói felület magyar nyelvű.

## Változásnapló

A teljes verziótörténet angol és magyar nyelven a [CHANGELOG.md](CHANGELOG.md) fájlban található.

## Tesztelés és ellenőrzés

A v2.7.0 öt tesztprojektje 334 ellenőrzést tartalmaz. Ezek közül 53 az online forrásokat teszteli helyi adatokkal, 9 a PNG-képkockák kezelését, 50 az átmeneti beállításokat, a profilokat és a tálcaszabályokat, 63 a gyorsítótárat és 159 az effekteket és az állóképek betöltését. A repó gyökeréből futtasd őket.

```powershell
dotnet run --project WallpaperEngine\Tests\WallpaperSources.Tests.csproj
dotnet run --project Tests\WallpaperTransitions.Tests\WallpaperTransitions.Tests.csproj
dotnet run --project Tests\WallpaperTransitionOptions.Tests\WallpaperTransitionOptions.Tests.csproj
dotnet run --project Tests\WallpaperStorage.Tests\WallpaperStorage.Tests.csproj
dotnet run --project Tests\WallpaperEffects.Tests -c Release
```

Az állóképes terhelési próbához futtasd a `dotnet run --project Tests/WallpaperStillStress.Tests -c Release -- 1440` parancsot. Öt ideiglenes képet használ, a váltásokat felgyorsítja, ellenőrzi a leállítást és a folytatást, majd eltávolítja a tesztképeket. Alapból minden tizedik váltás használ áttűnést. Minden váltáshoz add meg a szám után a `--fade` kapcsolót.

A külön memóriateszthez válassz legalább két másodperces, helyi H.264-videót. A teszt a LibVLC segédlejátszót és a képkockák felszabadítását vizsgálja. A teljes Windows-alkalmazásban külön ellenőrizd a privát memória és a .NET-memória alakulását a gyorsítótár feltöltése után.

Az opcionális cache-teszt háromszor betölt és kiürít 521 MiB szintetikus adatot. A futtatáshoz legyen 1 GiB szabad RAM és 600 MiB szabad ideiglenes tárhely. A videós tesztben a választható `--4k` kapcsoló minden ötödik kérésnél 3840 × 2160-as kimenetet kér.

```powershell
dotnet run --project Tests\WallpaperRetention.Tests -c Release
dotnet run --project Tests\WallpaperFrameStress.Tests -c Release -- "C:\Videos\test.mp4" 150 --4k
```

### Manuális ellenőrzések kiadás előtt
1. Állíts egy alkalmazást teljes méretűre, majd állítsd vissza: ellenőrizd az erőforrások felszabadítását és a videó folytatási pozícióját.
2. Állítsd az előtérbeli műveletet Leállításra, majd válts ismételten az asztal és egy alkalmazás között: ellenőrizd, nincs-e túlzott villogás.
3. Indíts és állíts le hangot egy másik alkalmazásban: ellenőrizd a némítást és a rövid késleltetés utáni hangvisszaállítást.
4. Hagyd a kijelzőt alvó állapotba kerülni, majd ébreszd fel: ellenőrizd a háttérképek helyreállását.
5. Mentsd a beállításokat videólejátszás közben a médiamappa módosítása nélkül: ellenőrizd, hogy ugyanaz a háttér folytatódik-e.
6. Keress az aktív online forrásokban, teszteld a lapozást és a minőségválasztást, tölts le minden forrásból egy engedélyezett mintát, és ellenőrizd, hogy bekerül-e a helyi diavetítésbe.
7. Görgess végig egy nagy találati listán, ismételj meg egy keresést, szakíts meg egy műveletet, majd nyisd újra a böngészőt: ellenőrizd az előnézetek gyorsaságát és a gyorsítótár újrafelhasználását.
8. Ellenőrizd, hogy a kikapcsolt források az alkalmazás újraindítása után is kikapcsolva maradnak-e, és a hordozható kiadás fut-e a cél Windows-rendszeren.

Lejátszási vagy integrációs hibák esetén ellenőrizd a `%APPDATA%\WallpaperThing\log.txt` fájlt. Az offline ellenőrzések nem helyettesítik a manuális felületi és élő forrásteszteket; az adapterek külső weboldalak HTML-szerkezetétől függenek, így ezek változásakor frissítésre lehet szükség.

## Licenc

MIT licenc.

## Felelősségkizárás

*Megjegyzés: A projekt független, nyílt forráskódú segédprogram, amely nem áll kapcsolatban a hivatalos Wallpaper Engine alkalmazással vagy fejlesztőivel; azok nem engedélyezték, nem tartják karban és nem támogatják hivatalosan.*

Az online háttérképek közvetlenül az eredeti forrásokból töltődnek le a felhasználó számítógépére. A WallpaperThing nem hosztolja és nem terjeszti tovább ezeket a fájlokat. A harmadik féltől származó tartalmakra a vonatkozó jogok és forrásfeltételek érvényesek. A kéréskorlátozás, gyorsítótárazás és külön bekapcsolható források csökkentik a felesleges adatforgalmat, de nem biztosítanak engedélyt harmadik féltől származó tartalmak elérésére vagy továbbterjesztésére. Tartsd tiszteletben a források korlátozásait, és szerezd be az esetleg szükséges engedélyt.
