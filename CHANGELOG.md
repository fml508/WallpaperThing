# Changelog / Változásnapló

[English](#english) | [Magyar](#magyar)

[README (English)](README.md) · [README (Magyar)](README.hu.md)

## English

### 3.0.0
- Bring tray shortcuts into one on-demand window with compact navigation and keyboard shortcuts.
- Add local filename search, image and video selection, and a transition preview using sample images.
- Add theme and language settings, pause diagnostic polling off-page and adapt panel tests.

### 2.9.0
- Add optional CPU, decoder, memory and power monitoring with staged cache limits, preload suspension and transition frame limits.
- Add foreground EXE rules, a Direct3D fullscreen hint and rule diagnostics. Keep active cache readers valid.
- Add a virtual-day policy test and temporary cache budget checks.

### 2.8.1
- In memory mode, prepare the incoming video frame before starting native playback. Release the temporary decoder before copying its output. Release scratch buffers larger than 4 MiB after capture.
- Use one decoding thread for frame extraction and request two for software playback. Stop a successfully frozen video before decoding the next still.
- Fit Online Wallpapers to the monitor work area and request the standard Windows caption. Add frame and window sizing checks.

### 2.8.0
- Open Settings, Online wallpapers and Diagnostics in a single on-demand process using the same executable. Closing the last window lets that process exit after pending work finishes. Playback, the tray icon and the shared media cache stay in the main process.
- Exchange commands over a local, current-user named pipe. Keep source cooldowns across window sessions. Show player and interface memory separately.
- Add a two-process window lifecycle test.

### 2.7.1
- Choose automatic, GPU-preferred (D3D11VA then DXVA2), or software playback. The main player can retry in software on a playback error. Transition capture remains separate.
- Read cached video into the VLC destination buffer. Show VLC hardware reports, software retries and available Windows GPU counters in detailed diagnostics.
- Test decoder options, process filtering, reads, seeks and cache eviction with an active reader.

### 2.7.0
- Separate stopping playback from clearing the shared media cache. Support automatic retention, no timer, immediate release or a 1, 5, 15 or 30 minute delay. An explicit clear takes effect once every monitor has stopped.
- Cancel preload on stop, reclaim idle entries gradually under memory pressure and protect open readers until they close.
- Decode still images for the visible area and skip video queue work between stills. Add cache status, image counters and a repeatable headless slideshow test.
- Add local startup recommendations, automatic and fixed performance profiles, and a manual override that preserves previous installations.
- Explain memory and video settings, keep Save visible, and group advanced diagnostics under an expandable summary.
- Exclude recognized taskbar flyouts, hidden-icon panels and tray menus from the foreground rule while keeping normal application windows eligible.

### 2.6.3
- Keep a stable subset of smaller files when a looping playlist exceeds the cache budget. Use finer automatic limits and count successful background loads separately.
- Preload the next group of wallpapers with one worker. Stream cold files over 8 MiB directly and avoid waiting for busy cache loads. Invalidate pending work on clear, memory pressure or reconfiguration.
- After all monitors stop for ten seconds, request a non-blocking collection if the last GC reported at least 128 MiB committed and readers and helper decoders are idle. Limit this to once every five minutes.
- Test cache selection, preload cancellation and repeated playback with partial and full budgets.

### 2.6.2
- Isolate the stress test PNG from the video cache, report temporary open failures and verify cleanup after decoding.
- Moved compressed media to bounded native buffers. Eviction and clearing release idle buffers immediately and defer active ones until the last reader closes. Improved automatic limits between cache tiers.
- Changed video transition frames to writable bitmaps and fixed pixelation for mixed image and video transitions.
- Distinguished working set, private working set where available, private commit, managed heap and LOH fragmentation. Added retired cache bytes, frame failure reasons, cancellation and retry counts.
- Wait for valid output dimensions and allow more time for concurrent monitors. Retry a transient decoder failure, end of stream or timeout once within a limited wait budget. A retry may use an earlier, lower-resolution frame. Memory mode keeps direct switching as its final fallback.
- Expanded regression coverage and added a cache retention workload and optional 4K frame output test.

### 2.6.1
- Fixed retained video frames by detaching the LibVLC error handler on every capture exit. Reused a bounded native buffer and released it on idle or memory pressure.
- Improved cleanup of players, cache readers, animations and monitor notifications. Reduced polling, directory scans and thumbnail work. Moved folder scans and thumbnail decoding off the UI thread.
- Added private and managed memory, buffer and resource counters. Fixed the transition settings test project and added cache, effects and video stress tests.

### 2.6.0
- Added optional shared LRU RAM cache for compressed media, independent stream leases, manual size cap and automatic recommendation from library size and available RAM
- Added experimental memory-only video frame extraction via a short-lived LibVLC software decoder, direct-switch fallback, optional PNG compatibility mode and disabled video transitions mode
- Added configurable snapshot resolution and live logical process I/O, cache and snapshot diagnostics
- Reduced repeated media enumeration with folder-change monitoring and periodic fallback; coalesced repeated log messages and avoided rewriting unchanged settings
- Preserved the native hardware-accelerated main player, existing transition effects and all online sources
- Added offline cache and recommendation regression tests; memory-only frame extraction requires Windows playback validation

### 2.5.0
- Added 15 transition effects for images and video-frame transitions: Zoom In, Zoom Out, Zoom Fade, Fade to Black, Push, Wipe, Diagonal Slide, Rotate, horizontal and vertical flip, Cube, Circle Reveal, Pixelate, Blur Fade and Glitch
- Moved transition selection and factories to a central catalog and registry, with modular effect implementations
- Added persistent transition duration (100–3000 ms, default 800 ms), transition direction and a selectable random-effect pool
- Preserved existing transition names, playback policies, single native video player per monitor and the online source system
- Added option-validation and random-selection regression checks; custom animations restore temporary visual state on completion or cancellation
- Cube and flip are lightweight 2D projections; pixelation uses small temporary image proxies; video transitions still use briefly frozen frames

### 2.4.1
- Fixed the unwanted LibVLC snapshot preview in the top-left corner during transitions
- Extended the existing image transition effects to image-to-video, video-to-image and video-to-video switches using temporary video-frame snapshots
- Reused one hardware-accelerated native video player per monitor; transitions use briefly still frames rather than mixing two continuously playing videos
- Added cancellation, snapshot timeouts, frame cleanup and a direct-switch fallback when native video snapshots are unavailable
- Prevented automatic slideshow ticks from interrupting an in-progress media transition
- Kept the playback actions, stop/resume behavior and resource release integrated with the transition lifecycle
- Updated the transition settings label and added offline snapshot lifecycle regression checks

### 2.4.0
- Added DesktopHut as a third online wallpaper source, with original video downloads and source-specific filtering; disabled by default
- Added persistent per-source enable/disable settings and direct links to provider terms and policies
- Added shared per-provider request throttling, including CDN requests and redirects
- Added session-wide provider blocking on HTTP 403 and Retry-After handling for HTTP 429, without automatic retries
- Added a bounded 10-minute search cache and thumbnail memory cache
- Optimized preview loading with visible-area prioritization, bounded concurrency and cancellation instead of waiting for the entire result list
- Improved thumbnail request scheduling while retaining stricter mixed-request spacing and adaptive slowdown after HTTP 429
- Removed the shared thumbnail batch timeout that could leave later results without previews; individual requests still time out
- Added a persistent 24-hour thumbnail cache with size and entry limits, expiry and invalid-image cleanup
- Expanded offline regression coverage for DesktopHut parsing, source preferences, request protections, caching and preview optimization
- All 49 offline source/downloader regression checks passed on Windows

### 2.3.0
- Added a native online wallpaper browser with MoeWalls and MotionBGS integration
- Added a reusable multi-source architecture for future website adapters
- Parallel search, source filtering, thumbnails, pagination and duplicate-result filtering
- Direct local downloads with quality selection, progress, cancellation and basic file validation
- Automatic media library refresh and optional immediate wallpaper selection after downloading
- Added local source metadata in sidecar JSON files alongside downloaded videos
- Added AngleSharp for HTML parsing and offline source/downloader test fixtures
- Added a NuGet-based LibVLC fallback for development when the embedded archive is missing

### 2.2.0
- Redesigned playback rules for foreground, maximized and fullscreen applications, other-application audio and display sleep
- Added configurable playback actions: Keep playing, Mute, Pause and Stop, with the strictest applicable rule taking precedence
- Added maximized-window detection, audio monitoring and display power-state monitoring
- Added memory/resource release when stopping wallpaper playback; the original Windows background is shown while stopped
- Resume videos from their previous playback position after stopping
- Preserve the current wallpaper when applying settings without changing the media folder, and keep the slideshow order unless shuffle mode changes
- Replaced the previous foreground/fullscreen checkboxes with configurable action selectors; existing users should review the new settings

### 2.1.1
- Fixed a crash when Windows Explorer restarts; the wallpaper now comes back
- Fixed: an interrupted LibVLC extraction or an update could leave broken or old libraries in use
- Errors are now written to `log.txt`

### 2.1.0
- Optional video audio
- Rules for foreground and fullscreen programs
- Fixed image shifting during transitions

### 2.0.0
- Video wallpapers, transitions and different wallpaper per monitor
- Follows monitor changes
- Single-file portable executable with bundled LibVLC
- Windows 11 24H2 fix

### 1.1.0
- Multi-monitor support, pause from the tray and start with Windows

### 1.0.0
- Image slideshow as desktop background: custom folder, interval, shuffle, saved settings

---

## Magyar

### 3.0.0
- A tálca parancsai közös ablakot nyitnak, kis méretben összecsukott navigációval és gyorsbillentyűkkel.
- Keresés helyi fájlnevek között, képek és videók kiválasztása, átmeneti előnézet mintaképekkel.
- Téma- és nyelvválasztás, a nem látható diagnosztikai oldal lekérdezéseinek leállítása és frissített felülettesztek.

### 2.9.0
- Opcionális CPU-, videódekóder-, memória- és energiafigyelés, lépcsőzetes gyorsítótárkeret, előtöltési szünet és átmeneti felbontáskorlát.
- Előtérben lévő EXE-k szabályai, teljes képernyős Direct3D-jelzés és szabálydiagnosztika. Az aktív olvasók érvényesek maradnak.
- Virtuális egynapos szabályteszt és ideiglenes gyorsítótárkeret ellenőrzése.

### 2.8.1
- Memória módban a következő videó átmeneti képkockája a natív lejátszás indítása előtt készül el. A segédlejátszó még a másolás előtt felszabadul. A 4 MiB-nál nagyobb átmeneti puffer a képkockakérés végén felszabadul.
- A képkockák kinyeréséhez egy, a szoftveres lejátszáshoz két dekódolószálat kérünk. Sikeres képkockamentés után a videó még a következő állókép dekódolása előtt leáll.
- Az Online hátterek ablak a monitor munkaterületéhez igazodik, szabványos Windows-címsorral. Új tesztek ellenőrzik a képkockák és az ablak méretezését.

### 2.8.0
- A beállítások, az online hátterek és a diagnosztika közös, igény szerint induló folyamatban nyílnak meg ugyanabból az EXE-ből. Az utolsó ablak bezárása és a folyamatban lévő műveletek lezárása után ez a folyamat kilép. A lejátszás, a tálcaikon és a médiagyorsítótár a főfolyamatban marad.
- A két folyamat az aktuális felhasználóra korlátozott helyi csatornán kommunikál. Az online források várakozási ideje újranyitáskor is érvényes. A diagnosztika külön jelzi a lejátszó és a felület memóriahasználatát.
- Új teszt ellenőrzi két folyamatban az ablakok megnyitását és bezárását.

### 2.7.1
- A videólejátszás automatikus, GPU-t előnyben részesítő (D3D11VA, majd DXVA2) vagy szoftveres lehet. Lejátszási hiba esetén a fő lejátszó szoftveresen is újrapróbálkozhat. Az átmeneti képkockák külön készülnek.
- A gyorsítótárazott videó közvetlenül a VLC célpufferébe olvasható. A részletes diagnosztika mutatja a VLC hardveres jelzéseit, a szoftveres újrapróbálkozásokat és az elérhető Windows GPU-számlálókat.
- Új tesztek ellenőrzik a dekóderbeállításokat, a folyamatszűrést, az olvasást, a pozicionálást és az aktív olvasó melletti cache-ürítést.

### 2.7.0
- A lejátszás leállítása és a közös médiatár ürítése külön választható. A megőrzés lehet automatikus, időkorlát nélküli, azonnali ürítés vagy 1, 5, 15, illetve 30 perc. A külön kért azonnali ürítés az utolsó háttér leállásakor lép életbe.
- Leálláskor megszakad az előtöltés. Kevés szabad memória esetén fokozatosan felszabadulnak a használaton kívüli adatok. A nyitott olvasók bezárásig használhatók.
- Az állóképek a látható területhez igazodnak. Két állókép között kimarad a felesleges videóművelet. A diagnosztika jelzi a tár állapotát és a képbetöltéseket. Új teszt ellenőrzi a diavetítést grafikus asztal nélkül.
- Helyi felmérés induláskor, automatikus és rögzített teljesítményprofilok, valamint a korábbi beállításokat megőrző egyéni mód.
- Magyarázatok a memória és a videó beállításaihoz, mindig látható mentés és lenyitható részletes diagnosztika.
- Az előtérszabály figyelmen kívül hagyja a felismert tálcapaneleket, a rejtett ikonok ablakát és a tálcamenüket. Az alkalmazásablakokra továbbra is érvényes.

### 2.6.3
- Ha a lejátszási lista túl nagy, a kisebb fájlok több körön át a gyorsítótárban maradnak. Finomabb lépésekben számol az automatikus keret, és külön számláló jelzi a sikeres előtöltéseket.
- Egy háttérfeladat tölti elő a következő háttereket. A 8 MiB feletti, még nem tárolt fájlok azonnal megnyithatók közvetlenül. Foglalt cache esetén a lejátszás nem vár a betöltésre. Ürítés, memóriahiány és átállítás érvényteleníti a függő kéréseket.
- Ha minden monitoron legalább tíz másodperce áll a lejátszás, nincs aktív olvasó vagy segéddekóder, és az utolsó GC legalább 128 MiB lekötött memóriát jelzett, a program nem blokkoló szemétgyűjtést kér. Erre legfeljebb ötpercenként egyszer kerülhet sor.
- Új tesztek ellenőrzik a fájlok kiválasztását, az előtöltés megszakítását és az ismételt lejátszást kisebb és teljes kerettel.

### 2.6.2
- A stresszteszt PNG-je külön gyorsítótárat kapott. A teszt jelzi az átmeneti megnyitási hibákat, és ellenőrzi a memória felszabadítását a dekódolás után.
- A tömörített média méretkorlátos natív pufferekbe került. Törléskor vagy ürítéskor a szabad blokkok azonnal felszabadulnak, a használt blokkok az utolsó olvasó bezárásakor. Az automatikus keret két méretlépcső között is igazodik a mappához.
- A videós átmenetek írható képfelületeket használnak. A pixeles effekt vegyes kép- és videóváltásokkal is működik.
- Külön látható a teljes munkakészlet, ahol elérhető a privát munkakészlet, a privát lekötés, a .NET-halom és a LOH töredezettsége. Megjelenik az olvasóra váró törölt adatmennyiség, a képkockahibák oka, a megszakítások és az újrapróbálkozások száma.
- A program megvárja az érvényes képméretet, és több időt ad az egyidejű kérelmeknek. Dekóderhiba, videóvég vagy időtúllépés esetén egyszer újrapróbálkozhat korlátozott várakozással. Ilyenkor korábbi, kisebb felbontású kép is használható. Végső esetben a memóriamód közvetlenül vált.
- Bővültek a regressziós tesztek. Új teszt méri az ürítés után megtartott memóriát, a képkockatesztben 4K-s kimenet is választható.

### 2.6.1
- A program minden képkockakérés végén leiratkozik a LibVLC hibaeseményéről, így a korábbi képkockák felszabadulhatnak. A korlátozott méretű közös puffert üresjáratban vagy memóriahiány esetén elengedi.
- Javult a lejátszók, gyorsítótár-olvasók, animációk és kijelzőértesítések lezárása. Ritkult a lekérdezés, a mappák beolvasása és az előnézetek frissítése. A mappák felmérése és a bélyegképek dekódolása háttérszálon fut.
- A diagnosztika külön jelzi a privát és a .NET-memóriát, a puffer méretét és az aktív erőforrásokat. Javult az átmeneti beállítások tesztprojektje, bővültek a gyorsítótár-, effekt- és videótesztek.

### 2.6.0
- Opcionális közös LRU RAM-cache a tömörített médiához, független stream-lease-ekkel, kézi méretkorláttal és mappaméret/elérhető RAM alapján számolt ajánlással
- Kísérleti memóriaalapú videóképkocka-kinyerés rövid életű LibVLC szoftveres dekóderrel, közvetlen váltás tartalék megoldással, opcionális PNG-kompatibilitási és kikapcsolt videós átmeneti móddal
- Állítható képkockafelbontás és élő logikai folyamat-I/O, cache és képkocka diagnosztika
- Ritkább médiamappa-beolvasás fájlváltozásfigyeléssel és periodikus tartalék ellenőrzéssel; azonos naplóüzenetek összevonása és változatlan beállítások újraírásának elkerülése
- A fő natív hardveresen gyorsított lejátszó, a meglévő átmenetek és online források megőrzése
- Új offline cache- és ajánlási regressziós tesztek; a memóriaalapú képkockakérés Windows-lejátszási ellenőrzést igényel

### 2.5.0
- 15 új kép- és videóképkocka-átmenet: nagyítás, kicsinyítés, nagyítás és áttűnés, feketébe áttűnés, kitolás, felfedés, átlós csúsztatás, forgatás, vízszintes és függőleges átfordulás, kockaforgatás, kör alakú felfedés, pixelesedés, elmosódás és áttűnés, valamint Glitch
- Az effektválasztás és létrehozás központi katalógusba és regiszterbe került, moduláris effektimplementációkkal
- Menthető átmeneti időtartam (100–3000 ms, alapérték 800 ms), irány és választható véletlenszerű effektlista
- A meglévő effektnevek, lejátszási szabályok, a monitoronkénti egy natív videólejátszó és az online forrásrendszer megmaradtak
- Új beállításvalidálási és véletlenszerű kiválasztási regressziós ellenőrzések; az egyedi animációk befejezéskor vagy megszakításkor visszaállítják az ideiglenes vizuális állapotot
- A kocka és átfordulás könnyű 2D vetítési közelítés, a pixelesedés kis ideiglenes képeket használ; a videós átmenetek továbbra is röviden kimerevített képkockákkal működnek

### 2.4.1
- A bal felső sarokban megjelenő nem kívánt LibVLC képkocka-előnézet javítása
- A meglévő képátmeneti effektek kiterjesztése kép–videó, videó–kép és videó–videó váltásokra ideiglenes videóképkockákkal
- Monitoronként továbbra is egy hardveresen gyorsított natív lejátszó használata; az effekt idejére röviden kimerevített képkockák jelennek meg, nem két folyamatosan mozgó videó keverése
- Megszakítás, képkocka-időkorlát, ideiglenes fájlok takarítása és közvetlen váltás tartalék megoldásként, ha a natív videóképkocka nem érhető el
- Az automatikus diavetítési időzítő nem szakítja meg a folyamatban lévő médiaváltást
- A meglévő lejátszási műveletek, leállítás/folytatás és erőforrás-felszabadítás integrálása az átmenetek életciklusába
- Az átmenet beállítási feliratának és az offline képkocka-életciklus teszteknek a frissítése

### 2.4.0
- A DesktopHut hozzáadása harmadik online háttérképforrásként, eredeti videók letöltésével és forrásspecifikus szűréssel; alapértelmezetten kikapcsolva
- Tartósan mentett, forrásonkénti be- és kikapcsolási beállítások, valamint közvetlen hivatkozások a szolgáltatók felhasználási feltételeire és szabályzataira
- Közös, szolgáltatónkénti kéréskorlátozás, a CDN-kérésekkel és átirányításokkal együtt
- HTTP 403 esetén a szolgáltató blokkolása az alkalmazás teljes munkamenetére; HTTP 429 esetén a Retry-After kezelése, automatikus újrapróbálkozás nélkül
- Korlátozott méretű, 10 perces keresési gyorsítótár és memóriában tárolt előnézeti gyorsítótár
- Az előnézetbetöltés optimalizálása a látható terület előnyben részesítésével, korlátozott párhuzamossággal és megszakítási lehetőséggel, a teljes találati lista betöltésének kivárása helyett
- Az előnézeti kérések ütemezésének javítása, a vegyes kérések szigorúbb időközének és a HTTP 429 utáni adaptív lassításnak a megtartásával
- A közös előnézetbetöltési időkorlát eltávolítása, amely miatt a későbbi találatok előnézet nélkül maradhattak; az egyedi kérések időkorlátja megmaradt
- Tartós, 24 órás lemezes előnézeti gyorsítótár méret- és elemszámkorláttal, lejáratkezeléssel és a hibás képek eltávolításával
- Az offline regressziós tesztek kibővítése a DesktopHut HTML-feldolgozására, a forrásbeállításokra, a hálózati védelemre, a gyorsítótárazásra és az előnézet-optimalizálásra
- Mind a 49 offline forrás- és letöltőregressziós ellenőrzés sikeresen lefutott Windows alatt

### 2.3.0
- Natív online háttérkép-böngésző MoeWalls- és MotionBGS-integrációval
- Új weboldaladapterek hozzáadását megkönnyítő, újrafelhasználható többforrásos architektúra
- Párhuzamos keresés, forrásszűrés, előnézeti képek, lapozás és ismétlődő találatok szűrése
- Közvetlen helyi letöltés minőségválasztással, folyamatjelzéssel, megszakítási lehetőséggel és alapvető fájlellenőrzéssel
- A médiakönyvtár automatikus frissítése és a letöltött háttér opcionális azonnali beállítása
- Helyi forrásmetaadatok mentése a letöltött videók melletti JSON-fájlokba
- AngleSharp hozzáadása HTML-feldolgozáshoz, valamint offline forrás- és letöltőtesztek
- NuGet-alapú LibVLC tartalék megoldás fejlesztői buildekhez, ha hiányzik a beágyazott archívum

### 2.2.0
- A lejátszási szabályok átalakítása az előtérben, teljes méretben vagy teljes képernyőn futó alkalmazásokra, más alkalmazások hangjára és a kijelző alvó állapotára
- Beállítható lejátszási műveletek: Fut tovább, Némítás, Szünet és Leállítás; a legszigorúbb alkalmazható szabály élvez elsőbbséget
- Teljes méretű ablakok érzékelése, hangfigyelés és a kijelző energiaállapotának figyelése
- Memória és erőforrások felszabadítása a háttérlejátszás leállításakor; leállított állapotban az eredeti Windows-háttér látható
- A videók folytatása a leállítás előtti lejátszási pozícióból
- A jelenlegi háttér megtartása a beállítások alkalmazásakor, ha a médiamappa nem változik; a diavetítés sorrendjének megőrzése, ha a véletlenszerű mód nem változik
- A korábbi előtér- és teljes képernyős jelölőnégyzetek lecserélése beállítható műveletválasztókra; a meglévő felhasználóknak érdemes átnézniük az új beállításokat

### 2.1.1
- A Windows Intéző újraindításakor jelentkező összeomlás javítása; a háttérkép ismét megjelenik
- Javítás: a megszakított LibVLC-kicsomagolás vagy egy frissítés miatt hibás vagy elavult könyvtárak maradhattak használatban
- A hibák naplózása a `log.txt` fájlba

### 2.1.0
- Opcionális videóhang
- Szabályok az előtérben és teljes képernyőn futó programokra
- A képek átmenetek közbeni elcsúszásának javítása

### 2.0.0
- Videós háttérképek, átmeneti effektek és monitoronként eltérő háttérkép
- A monitorok változásainak követése
- Egyetlen hordozható futtatható fájl beágyazott LibVLC-vel
- Windows 11 24H2 javítás

### 1.1.0
- Többmonitoros támogatás, szüneteltetés a tálcaikon menüjéből és Windowszal együtt történő indítás

### 1.0.0
- Képes diavetítés asztali háttérként: egyéni mappa, váltási időköz, véletlenszerű sorrend és mentett beállítások
