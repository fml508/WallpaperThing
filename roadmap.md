# WallpaperThing – fejlesztési ütemterv

**Fejlesztési verzió** · v3.0.0.0  
**Frissítve** · 2027. január 1.

A 3.0.0 célja az egységes kezelőfelület. A 2.9.0 automatikus teljesítménykezelése és egyedi szabályai megmaradnak.

A verziószámok tervezett mérföldkövek. A jelölőnégyzetek a még elvégzendő munkát mutatják. A részletes működési szabályok és az ellenőrzési feltételek javaslatok.

| Verzió | Fő cél | Állapot |
| --- | --- | --- |
| 2.9.0 | Automatikus teljesítménykezelés és alkalmazásonkénti szabályok | Forrás elkészült |
| 2.9.1 | Stabilitás és hosszú távú terheléses tesztek | Ellenőrzés nyitva |
| 3.0.0 | Egységes kezelőfelület | Windows-tesztre vár |
| 3.1.0 | Lejátszási listák és kedvencek | Következő |
| 3.2.0 | Monitoronkénti vezérlés | Tervezett |
| 3.3.0 | Időzített háttérváltás | Tervezett |
| 4.0.0 | Interaktív hátterek | Kutatási irány |

## 2.9.0 – Automatikus teljesítménykezelés

### A gép terhelésének követése

- [ ] Az induláskori gépfelmérés mellett futás közben is figyelni a szabad RAM-ot, a CPU-terhelést, az energiaellátást és ahol elérhető, a GPU és a videómemória használatát.
- [ ] Ritkábban mintavételezni, amikor a lejátszás áll. A hiányzó mérőszámokat külön jelezni.
- [ ] Tartós memóriahiánynál először az előtöltést szüneteltetni, majd fokozatosan felszabadítani a használaton kívüli gyorsítótárat. Az aktív olvasókat védeni.
- [ ] A terhelés csökkenése után fokozatosan visszaállítani a keretet. Rövid terhelési tüskék miatt ne váltogasson a program két profil között.
- [ ] Megőrizni a kézi beállításokat és a felhasználó által megadott memóriakorlátot.

### Alkalmazásonkénti lejátszási szabályok

- [ ] Futó alkalmazásból vagy kiválasztott EXE-fájlból lehessen szabályt létrehozni, módosítani és kikapcsolni.
- [ ] Felismerni a teljes képernyős játékokat. A tálca, a rejtett ikonok és a WallpaperThing saját ablakai továbbra se váltsanak ki téves leállítást.
- [ ] A diagnosztikában megmutatni, melyik szabály aktív, mit változtatott és mikor áll vissza a lejátszás.
- [ ] Kilépés vagy fókuszváltás után újraértékelni a szabályokat. A felhasználó által kézzel leállított háttér maradjon leállítva.

**Példák választható szabályokra**

| Előtérben lévő alkalmazás | Kívánt viselkedés |
| --- | --- |
| Discord | A lejátszás folytatódik |
| Chrome | A videó elnémul |
| League of Legends | A háttér leáll |
| Photoshop | A gyorsítótár kerete csökken |
| OBS Studio | A lejátszás szünetel, a kép megmarad |
| Ismeretlen teljes képernyős játék | A háttér leáll, a nélkülözhető memória felszabadul |

**Javasolt elsőbbség** · Kézi leállítás → kijelző alvó állapota → egyedi alkalmazásszabály → általános lejátszási szabály → automatikus profil. A közös gyorsítótár ürítésekor a többi monitor aktív lejátszását is figyelembe kell venni.

**Ellenőrzés** · Játék és böngésző közötti gyors váltás, tálcamenü megnyitása, töltő kihúzása és visszadugása, valamint hiányzó GPU-adatok mellett is kiszámítható marad a lejátszás. Az automatika saját CPU- és memóriaköltsége külön mérhető.

## 2.9.1 – Stabilitás és hosszú távú tesztek

- [ ] Azonos médiakészlettel, váltási idővel és effekttel összehasonlítani a 2.8.1.0 és a 2.9.0 méréseit.
- [ ] Rövid ellenőrzést és többórás tesztet futtatni állóképekkel, videókkal és vegyes listával. A véletlenszerű effekteknél naplózni a sorrendet.
- [ ] Ismételni a leállítás, megtartás, folytatás és ürítés ciklusait kikapcsolt, részleges és teljes médiagyorsítótárral.
- [ ] Automatikusan váltogatni a beállítások, a diagnosztika és az online böngésző ablakait. Külön mérni a lejátszó és a kezelőfelület folyamatát.
- [ ] Naplózni a privát munkakészletet, a privát lekötést, a nyitott olvasókat, a rendszerfogantyúkat, a képkockahibákat és az újrapróbálkozásokat.

**Ellenőrzés** · A bemelegedés után azonos lejátszási állapotokat hasonlítunk össze. A teszt jelzi a tartós növekedést, a lezáratlan olvasókat és a beragadt segédfolyamatokat. A mérésből visszakereshető, melyik műveletnél történt az eltérés.

<!-- WallpaperThing-3.0.0 -->
## 3.0.0 – megvalósítás és ellenőrzés

Az egyablakos felület forrása elkészült. A jelölések a megírt funkciókra vonatkoznak. A Windows-fordítás és a kézi próba még hátravan.

- [x] Közös ablak hat oldallal a külön kezelőfolyamatban.
- [x] Helyi fájlkeresés, háttérválasztás és effektelőnézet.
- [x] Témaválasztó, kompakt navigáció és billentyűparancsok.
- [ ] A fennmaradó magyar állapotüzenetek és a tálcamenü angol fordítása.
- [ ] Windows 10 és 11 alatt ablakméretezés, 100–200% DPI, natív ablakgombok és oldalak közötti váltás ellenőrzése.
- [ ] A 2.9.1-ben tervezett hosszú, valós memória- és dekódertesztek elvégzése.

A következő funkcionális mérföldkő a 3.1.0, a kedvencek és a lejátszási listák.
<!-- /WallpaperThing-3.0.0 -->

## 3.0.0 – Egységes kezelőfelület

- [x] Egyetlen, külön folyamatban futó ablakba rendezni a kezelőfelületet. Az utolsó ablak bezárásakor a háttér lejátszása folytatódjon.
- [x] Oldalsávból elérhetővé tenni a kezdőlapot, a helyi médiatárat, az online háttereket, az effekteket, a teljesítményt és a beállításokat.
- [x] Előnézetet adni az átmenetekhez. A memória- és videóbeállítások mellett röviden leírni, kinek melyik opció ajánlott.
- [ ] Magyar és angol felületet, világos, sötét és rendszerkövető témát, keresést és billentyűzetes navigációt biztosítani.
- [ ] Megőrizni a korábbi beállításokat. A kedvencek, listák és monitorok nézeteit a hozzájuk tartozó funkciókkal együtt bevezetni.

**Ellenőrzés** · Kis kijelzőn és nagy Windows-méretezésnél is elérhető a mentés, a kis méret és a bezárás. A felület többszöri újranyitása nem indít párhuzamos lejátszókat.

## 3.1.0 – Lejátszási listák és kedvencek

- [ ] Képeket és videókat kedvencnek jelölni, névvel ellátott listákba rendezni, átrendezni és szűrni.
- [ ] Listánként beállítani a sorrendet, a keverést, a váltási időt és az átmeneteket.
- [ ] Megjegyezni a lejátszási pozíciót, a hiányzó fájlokat pedig átugrani és jelezni.

**Ellenőrzés** · Újraindítás után megmaradnak a listák és a beállítások. Egy elem eltávolítása a listából érintetlenül hagyja az eredeti fájlt.

## 3.2.0 – Monitoronkénti vezérlés

- [ ] Kijelzőnként külön hátteret, listát, átmenetet és lejátszási szabályt választani.
- [ ] Válthatóvá tenni a szinkronizált és a független lejátszást. Kijelölni, melyik monitor adhat hangot.
- [ ] Kijelző csatlakoztatásakor vagy leválasztásakor megőrizni a kiosztást és a közös gyorsítótár érvényes bejegyzéseit.

**Ellenőrzés** · Az egyik monitoron indított játék mellett a másik kijelző a saját szabálya szerint működik. Visszacsatlakoztatás után helyreáll a korábbi kiosztás.

## 3.3.0 – Időzített háttérváltás

- [ ] Napszak és hét napja alapján háttérhez, listához vagy profilhoz rendelni időszakokat.
- [ ] Megjeleníteni a következő váltást, jelezni az ütközéseket és lehetővé tenni az ideiglenes kézi felülbírálást.
- [ ] Alvás után az aktuális időszakot alkalmazni, a kimaradt váltások végigjátszása nélkül.

**Ellenőrzés** · Éjfélen átnyúló időszak, óraátállítás és alvásból visszatérés után is a várt háttér jelenik meg.

## 4.0.0 – Interaktív hátterek

- [ ] Egy helyi mintaháttérrel kipróbálni az egérmozgásra vagy hangra reagáló effekteket.
- [ ] Megvizsgálni az elkülönített futtatást, a jogosultságokat, az energiaigényt és az erőforráskorlátokat.
- [ ] Biztosítani, hogy az interaktivitás kikapcsolható legyen, és hiba esetén vissza lehessen térni egy állóképhez.

**Döntési pont** · A prototípus mérései alapján kiválasztani a támogatott formátumokat és a megjelenítés módját. A hagyományos kép- és videólejátszás önállóan is használható maradjon.
