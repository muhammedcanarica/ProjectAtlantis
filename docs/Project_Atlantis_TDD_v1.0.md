# Project Atlantis | Technical Design Document
**v2.0 · 12 Aralık 2026 · Unity 6000.6.5f1 · C# · URP**

Durum: GDD v2.0'a (12.12.2026, cozy canlı kazı ve otomasyon) bağlı teknik tasarım. Dosya adı eski bağlantılar için `v1.0` kaldı. §01–§11 v2'ye göre güncellendi; önceki hali `docs/archive/TDD_v1.0_kurtarma-makine_2026-12-12.md`. §12–§33 uygulama kayıtlarıdır ve tarihseldir: o bölümlerdeki eleme, mineral, satış, kurtarma, dalgıç ekipmanı ve oksijen davranışları v2'de aktif oynanışta kapalıdır (§00, §34). Takvim/süre sınırı yok.

## 00 | v2 teknik kuralları (ATL-C01)
- Aktif oynanış: kazı (yengeç, salyangoz) → kum deposu → gemide teslim → doğrudan para → canlı seviyesi/satın alma.
- Teslimde para: gemideki teslim komutu kumu oyuncu deposundan çıkarır ve aynı işlemde ortak bakiyeye ekler. Ödeme tam litre üzerinden yapılır; litreden küçük artık kaybolmaz, gemide saklanıp sonraki teslimde ödenir. Fiyat veride (`BoatSedimentDefinition`), kodda sabit yok.
- Eski sistemler (eleme, mineral satışı, kargo satışı, kurtarma, balon, ipucu/keşif noktası, crafting, dalgıç ekipmanı, su jeti, matkap, oksijen/basınç/ölüm) **silinmez**: tek bir oynanış kuralı bayrağıyla aktif oyunda kapalıdır; eski regresyon testleri bayrağı açarak eski davranışı doğrulamaya devam eder.
- Kayıt şeması değişmez veya yalnız isteğe bağlı alan eklenir; eski kayıtlar yüklenir, eski alanlar okunur ve korunur, sessiz sıfırlama yoktur.
- Multiplayer kodu yazılmaz; yerel tek yazıcı ve komut sözleşmesi korunur.

## 01 | Başlangıç durumu ve kaynaklar
Referanslar: `docs/GDD_Kurtarma.md` (P6), `docs/TDD.md` (§14–18 dahil, GitHub main), `docs/GorselStil.md` (V01), kullanıcı tarafından paylaşılan V02 raporu ve manuel kabul. GitHub'daki TDD V01 sonuna kadar okunabildi; V02 yerel kodu bu çalışma kapsamında incelenmedi. Yerel HEAD son raporda `84007d9`, V02 push edilmemişti; güncel Git durumu D00'da tekrar kontrol edilir.

| Önceki aşama | Raporlanan doğrulama |
|---|---|
| P6 | EditMode 228/228, PlayMode 146/146, build/smoke PASS. |
| V01 | EditMode 228/228, PlayMode 147/147, build/smoke PASS. |
| V02 | EditMode 228/228, PlayMode 150/150, build/smoke PASS; kullanıcı manuel 8/8 PASS. |
| Ağ | Gerçek multiplayer NOT_RUN. |

V02 kullanıcı değerlendirmesi: ganimet/model 4/5, tekne 4/5, istasyon/HUD 3/5, batık/kalıntı/ekipman/efekt/canlılık/devam isteği 3/5. V01'e göre istasyon ve HUD 5→3, tekne 5→4, batık 2→3, kalıntı 1→3. V02 başlangıçta 4,2–4,4 sn takılma raporlandı; sebebi doğrulanmadı. Bu sonuçlar yeni kazı sistemine aktarılmış testler değildir.


## 02 | Mevcut sistemlerin v2 durumu
| Sistem / bileşen | v2 işlemi |
|---|---|
| Player, yüzme, kamera, Input System | Koru. |
| Kazı çekirdeği (`ExcavationGrid/State/Site`, Arcade maskeler, chunk kaydı) | Koru; tek kazı otoritesi. |
| `SedimentStock` (oyuncu ve canlı depoları) | Koru; dolunca kazı durur, kum kaybolmaz. |
| `BoatSedimentProcessor` / `SedimentProcessing` | Teslim noktası olarak koru; teslimde doğrudan para. Eleme partileri ve mineral çıktısı aktif oyunda kapalı, kayıt alanları okunur. |
| `OperationEconomy` | Bakiye, seviye ve satın alma koru. Kargo ve satış aktif oyunda kapalı. |
| `CreatureGrowthDefinition`, `CreatureCompanion`, komut ve binme | Koru; yengeç ve salyangoz beş seviye. |
| `BoatTerminal` | Mağaza koru (yalnız canlı seviyeleri ve canlı satın alma). Satış terminali aktif oyunda kapalı. |
| `PlayerVitals` (oksijen, basınç, sağlık, ölüm), `RecoveryBag` | Aktif oyunda kapalı; kod ve kayıt alanları korunur. |
| `DiverEquipment`, `DiverInstruments`, Jet/Drill aletleri, ekipman çarkı girişleri | Aktif oyunda gizli; eğitim alanı ve testler için kod korunur. |
| `SalvageWorld/Authority/Object`, balonlar, `BuriedSalvage` | Aktif oyunda kapalı; kayıt alanları okunur. |
| `ExpeditionState`, keşif noktaları, ipuçları, `MapHud` | Aktif oyunda kapalı. |
| Crafting, kamp bankası, kaynak düğümleri | Aktif oyunda kapalı (v1'den beri yeni içerikte yoktu). |
| `OperationGoals` | Yeni başlangıç adımları: kum kaz, teslim et, yengeci geliştir, salyangoz al, salyangozla kaz. |
| Manta / köpek balığı | Aktif oyunda değil; referans kod. |
| SaveManager / SaveData | Koru; şema uyumu, isteğe bağlı alan. |
| MusicManager, UnderwaterAtmosphere | Koru. |

## 03 | Mimari ve veri otoritesi
Tek Unity projesi, özellik bazlı modüller, KISS. Mevcut `Assets/Atlantis` asmdef yapısı korunur; yeniden yazma yok. Yeni asmdef yalnız bağımlılık sınırı gerektiriyorsa.

Akış: Input/UI → komut → yerel otorite → doğrulama → değişen durum → olay/sonuç → görsel temsil ve kayıt. UI veya VFX kendi başına para, stok ya da ilerleme değiştirmez. ScriptableObject tanımları salt okunur; runtime state ayrı tutulur. Kalıcı içerik ID'leri sahne adından bağımsızdır. Para ve adetler tamsayı, kum kütlesi gram (tamsayı), fizik koordinatları float. Başarısız işlem yan etkisiz kalır.

| Veri | Sorumluluk |
|---|---|
| `ExcavationState` | Değişmiş chunk verileri, kütle, sürüm. |
| `SedimentStock` | Depo kütlesi, kapasite, bölge kütleleri. |
| `BoatSedimentDefinition` | Oyuncu depo kapasitesi, gemi deposu, litre fiyatı. |
| `CreatureGrowthDefinition` | Canlı seviyeleri: fiyat, güç, genişlik, hız, boy, prefab, depo, komut/binme. |
| `OperationEconomy` | Ortak bakiye, seviye kayıtları, satın alma. |
| Atlantis ilerlemesi (C05) | Açığa çıkan bölümler, final bayrağı. |

## 04 | Kazı zemini: D01 teknik deneyi
| Yaklaşım | Değerlendirme |
|---|---|
| Unity Terrain heightmap | Hızlı deney, doğal yükseklik değişimi; yerel collider güncelleme maliyeti ölçülmeli. |
| Chunk tabanlı özel heightfield mesh | Önerilen aday: bölgesel mesh/LOD ve değişen chunk güncelleme kontrolü. |
| Voxel/SDF | Tünel ve alttan oyma avantajı; yüksek mesh, fizik, kayıt/ağ maliyeti. Şimdilik zorunlu değil. |

D01 önce küçük temsilî yumuşak alan ve daha derin özel alan kurar. Heightfield prototipini ölç; Unity Terrain ve özel mesh arasında veriye göre karar ver. Heightfield tek XZ konumunda tek yükseklik tutar; serbest tünel/alttan oyma sağlamaz. Derin mağaralar elle tasarlanmış mesh ve kaldırılabilir kaya/kapalı girişlerle yapılabilir. Gerçek voxel gereksinimi doğrulanırsa ayrı teknik karar gerekir.

Aday algoritma: alet ışını → kazılabilir yüzey/menzil/zemin tipi → etki yarıçapı içindeki örnekleri taban yüksekliğine kadar azalt → gerçek çıkarılan hacmi hesapla → tortu stoğu/kapasiteyi tek işlemde değiştir → yalnız değişen chunk ve sınır komşularını kirli işaretle → görsel mesh, normal ve collider'ı bütçeli güncelle. Kapasite yetersizse çıkarılan miktar sınırlandırılır; stok yok olmaz. Görsel ve fizik yüzeyleri arasındaki geçici fark sınırlandırılır, oyuncu/nesne zeminin altına düşmez.

Önerilen başlangıç ölçüleri: 16 m chunk, 0,5 m örnek aralığı; bunlar test hipotezi. Kürek tek darbe, vakum basılı tutulan kontrollü tick; aynı girdinin tekrar gönderilmesi ikinci ödül yaratmaz. Zemin kazı tabanı ve özel alan sınırları veriyle tanımlanır. Kazı parametreleri alet tanımlarında bulunur.

Gömülü fiziksel nesne, arazi örnekleriyle açıklık koşulu sağladıkça görünür/etkileşilebilir olur; gizli nesneye erken erişim önlenir. Sert engeller ve hassas eserler ayrı etkileşim yüzeyidir. Yenilenen kaynak alanları kalıcı keşif maskeleriyle kesişmez. D01 çıkış kriteri: iki alet farklı davranır, gerçek kazı ve collider tutarlıdır, tekrar kazıda kütle üretilmez, kayıt/yükleme çukuru korur, performans ölçülür.


## 05 | Kum ekonomisi
Kazıdan kabul edilen kum `SedimentStock` içinde gram olarak tutulur; kapasite doluysa kazı yan etkisiz durur. Gemide teslim: oyuncu deposu → gemi deposu → ödenebilir tam litreler bakiyeye eklenir, artık gram gemi deposunda kalır. Teslim ve ödeme tek komutta ve tek kayıtta yer alır; kayıt sırasında kesilen veya tekrar edilen istek ikinci ödeme üretemez. Para miktarı `floor(gram / (yoğunluk g/L)) × litre fiyatı`, litre fiyatı veridedir.

Canlı depoları (Sv 4–5) şimdilik elle oyuncuya aktarılır; doğrudan gemiye teslim ve balina taşıması C02/C03 işidir. Fiyat ve kapasite data asset'tedir; değerler taslaktır ve oynanış testiyle ayarlanır. Ortak bakiye negatif olamaz.

Eski D02.1 eleme akışı (rezervasyon → parti → mineral çıktısı → satış) kodda ve kayıtta kalır, aktif oyunda çağrılmaz. Eski kayıtta gemi deposunda kalan ham kum, ilk teslimde aynı kuralla ödenir; işlenmiş mineral ve kargo eşyaları kayıtta korunur ama satılamaz.

## 06 | Kurtarma, araçlar ve navigasyon (arşiv)
Kurtarma, balon, vinç, araç ve gemi seyahati v2'de kapsam dışıdır. `SalvageAuthority` durum makinesi, D04 operasyonları ve ilgili kayıt alanları kayıt uyumluluğu ve regresyon testleri için korunur. Önceki tasarım arşiv TDD §06'dadır. Harita büyürse bölge geçişi C05'te ayrıca tasarlanır.

## 07 | Canlılar ve otomasyon
Canlı = `CreatureGrowthDefinition` (seviye verisi) + `CreatureCompanion` (sahada komut, kazı, binme) + `CreatureToolVisual` (elde görünüm ve animasyon). Bugün tür kimliği kazı aleti türüne bağlıdır (`ExcavationToolKind.Shovel` = yengeç, `Vacuum` = salyangoz) ve canlılar tür başına tek kayıtla tutulur; aynı türden birden fazla canlı (C04) ve kazmayan taşıyıcı balina (C03) bu bağın gevşetilmesini gerektirir. Bu ayrım ATL-C01'de yapılmaz.

Otomasyon makine grafiği değil, canlı davranışıdır: komut alan canlı aynı kazı komutunu (`ExcavationSite.Dig`) çağırır, kendi deposuna yazar, dolunca durur ve bildirir. Hedef döngü (C02–C03): kazıcı dolunca bekler → taşıyıcı kumu alır → gemide teslim → kazıcı devam eder. Kum korunur: aktarım `SedimentStock.TransferTo` ile, teslim §05 kuralıyla. Sabit, düşük frekanslı karar tick'i; canlı başına pahalı her-kare sorgu yok. Kapalı oyunda üretim yok. Konum, emir ve canlı depoları kayda girer (C02).

Manta ve köpek balığı bağ kurma, besleme zamanlaması, sonar ve eyer kodu aktif oyunda değildir.

## 08 | Kalıcı dünya ve kayıt
Mevcut SaveManager atomik yazım altyapısı korunur: temporary file → doğrulama → atomik replace → backup; bozuk asıl kayıt backup ile denenir; gerçek kullanıcı kaydı üzerinde otomatik test yapılmaz (izole `-atlantisSaveRoot`).

v2 kuralı: şema sürümü gerekmedikçe artırılmaz. Eski alanlar (kargo, kurtarılan eşyalar, keşif, crafting bankası, eleme partileri, oksijen durumu) okunur ve yazılırken korunur; aktif oynanış onları değiştirmez. Yeni ilerleme (otomasyon atamaları, Atlantis ilerlemesi, final bayrağı) isteğe bağlı alanlarla eklenir. Eski başlangıç görevi adımları yüklenirken bilinmeyen adım olarak yok sayılır. Yalnız değişen kazı chunk'ları kaydedilir; içerik değişince eski delta körlemesine uygulanmaz.

## 09 | Performans ve sunum
Multiplayer kapsam dışı; ağ paketi eklenmez. Low Poly URP, mevcut ModelKit/VisualModels ve canlı modelleri. HUD bağlamsal: depo, bakiye, seçili canlı, görev. Performans kapısı: 1080p'de 60 FPS hedefi; her aşamada ortalama FPS, %1 low, GC, açılış ve kayıt boyutu aynı koşullarda ölçülür. Chunk ve aktif canlı sayısı ölçümle sınırlandırılır.

## 10 | Geliştirme sırası ve kabul kapıları
| İş | Çıkış ölçütü |
|---|---|
| C01 Sadeleştirme | Teslimde doğrudan para, çift ödeme yok; eski sistemler aktif oyunda kapalı; yeni başlangıç görevleri; eski kayıt yüklenir; tam regresyon; build. |
| C02 Canlı filosu ve kazı otomasyonu | Tür–alet ayrımı, kalıcı kimlik, aynı türden çok canlı, kazı alanı, otomatik teslim/dönüş, yönetim ekranı, kayıt; 1–50 canlı stres testi (§35). |
| C03 Balina taşıma ve lojistik | Balina modeli ve 5 seviye, toplama/teslim, hedef paylaşımı, binek, kayıt, balinalı/balinasız verimlilik ve 10/25/50 kazıcı performansı (§36). |
| C04 Gemi gelişimi ve filo kapasitesi | Beş gemi seviyesi ve modeli, ortak filo kapasitesi, yükseltme, kayıt, 64 canlı stres (§37). |
| C05-A Ahtapot ve Istakoz | İki yeni kazıcı tür, çok temaslı kazı yardımcısı, grup hücre rezervasyonu, binek, balina aktarımı, karma filo stresi (§38). |
| C05 Atlantis ilerlemesi | Kumun altındaki şehir bölümleri, açığa çıkma ölçümü, alan açılması. |
| C06 Final | Şehir görünümü sinematiği, final müziği, credits; tek sefer. |
| C07 Denge ve cozy görsel bütünlük | Fiyat/kapasite/süre ayarı oynanış testinden; low poly okunabilirlik; performans. |
| C08 Yayın kabulü | Baştan sona solo oyun, kayıt, performans, kullanıcı kabulü. |

Eski D07–D12 satırları arşivdedir (D00 §14). Sonraki işe geçiş kabul ölçütüyle belirlenir.

## 11 | Test matrisi ve çalışma kuralları
| Test alanı | Zorunlu senaryolar |
|---|---|
| EditMode | Kazı kütle/kapasite, teslim ödemesi (tam litre, artık, çift ödeme yok), ekonomi, seviye satın alma, kayıt uyumu, görev adımları. |
| PlayMode | Kazı/collider, canlı komut ve binme, teslim ve bakiye, mağaza, gizli ekipman, kapalı oksijen, save/reload, eski kayıt yükleme. |
| Eski regresyon | Eleme, kurtarma, ekipman, keşif ve oksijen testleri eski davranış bayrağı açık çalışır; silinmez. |
| Manuel | Kaz → teslim → para → geliştirme → salyangoz; kayıt/yükleme; müzik ve atmosfer. |
| Build / smoke | Windows x64 bağımsız build; izole save; açılış, oynanış, ikinci yükleme. |

Her görevde ilgili testler + tam regresyon. PASS/FAIL/NOT_RUN ayrı raporlanır. Davranışı tasarım gereği değişen test gerekçesiyle güncellenir; test keyfi silinmez. Kullanıcı testi olmadan eğlence PASS denmez.

Claude teknik lider ve doğrulayıcı; Codex Developer/Reviewer AgentOrchestrator köprüsüyle (tek yazıcı, en çok 4 tur). Aynı dosya/sahneye eşzamanlı yazma yok. Gerçek kayıt, ProjectSettings gürültüsü ve kullanıcı dosyaları korunur. GitHub push kullanıcı kabulünden sonra.

Açık teknik kararlar: tür–alet ayrımının biçimi, otomasyon tick ve limitleri, balinanın yol bulması, Atlantis bölüm verisi ve ilerleme ölçümü, final sahnesi, donanım/FPS hedefleri.

## 12 | D01 sonuçları: gerçek zamanlı fiziksel kazı (28.11.2026)
Uygulandı; kullanıcı manuel kabulü bekliyor. Eğlence, kullanıcı testi olmadan doğrulanmış sayılmaz.

| Konu | Karar / sonuç |
|---|---|
| Zemin backend'i | **Chunk tabanlı özel mesh heightfield** (16 m chunk, 0,5 m örnek, 33×33). Aynı 200 kazı girdisiyle Editor ölçümü (birkaç tekrar): mesh güncelleme ort. 0,62–0,68 ms, p95 ~0,9–1,1 ms, en kötü 1,0–2,7 ms; 33² Unity Terrain ort. 0,08–0,11 ms. Yükseklik hatası (fizik ışını ↔ ızgara) mesh 0,0 mm, Terrain 0,1 mm. Mesh maliyetinin ~0,54 ms'si MeshCollider pişirme; pişirme seçenekleri farkı değiştirmedi. Terrain güncellemesi ~6–7 kat ucuz, yine de mesh seçildi: görsel ve collider aynı mesh'ten aynı revizyonda üretilir (Terrain'in çizim LOD'u collider'dan sapabilir); Low Poly malzeme ve normal kontrolü; tek üçgen bölmesi hacim, zemin sorgusu ve mesh'te ortak; Coral Gardens'a SetHoles ile yama. Maliyet bütçenin çok altında: build'de collider yenileme ort. 0,51–0,66 ms, en kötü 1,44 ms. Terrain, pişirme darboğaz olursa ölçülmüş yedektir. Voxel kullanılmadı. Editor'da yönetilen tahsis ölçülemedi (`GC.GetAllocatedBytesForCurrentThread` Unity Mono'da hep 0); GC build'de ölçüldü (aşağıda). |
| Kurallar (Unity'den bağımsız) | `Core/Excavation`: `ExcavationGrid` örnekleri bölge genelinde bir kez saklar (chunk sınırında dikiş/çift sayım yok, dış halka tabana sabit). `ExcavationState.Dig` yalnız aşağı kazar, yarıçap/derinlik fırçası ve örnek başına taban uygular. Hacim = Σ üçgen XZ alanı × köşe düşüşü ortalaması. Gram tamsayıdır, yuvarlama kalanı taşınır ve kaydedilir. Kapasite dolunca kazı ikili aramayla küçültülür (kütle yok olmaz, oluşmaz). Tekrar komut `lastCommandId` ile reddedilir. Farklı ızgara sürümündeki kayıt saklanır, uygulanmaz ve kazı kilitlenir. |
| Unity tarafı | `ExcavationSite`: chunk başına Mesh + MeshCollider, aynı kare ve aynı revizyonda. Kirli chunk kuyruğu kare başına 2 chunk bütçeli. Normaller paylaşılan ızgaradan (dikişsiz gölge; komşu chunk da kirlenir). `IsPublished`, collider'ın son kazıyı gösterip göstermediğini söyler. Kazılan bölgedeki yükler `SalvageObject.ResetGroundRest` ile yeniden oturur. `WorldBoundary` bölgede kazılmış yüzeyi zemin sayar. |
| Aletler | Kürek: basış başına tek darbe (r 0,55 m, 0,12 m, 0,35 s). Vakum: tutuldukça tick (r 1,1 m, 0,025 m, 0,08 s); bırakınca, menüde ve ölümde durur. Değerler `Content/Data/Excavation/Tool_*.asset`; fiyat alanı prototip (0). Girdi mevcut UseTool (sol fare / RT); alet değiştirme istasyonu E/A. Kum partikülü, kürek sesi/animasyonu, vakum döngü sesi ve titreşimi. Kapasite 60 kg (prototip, `ExcavationSite`). |
| Gömülü nesne | `BuriedExcavationObject`: üst ayak izinin %60'ı açık, collider yayımlanmış ve yukarı yol boşsa `SalvageObject` etkinleşir. Yol geçici olarak kapalıysa 0,5 s'de bir yeniden denenir. Durum kaydedilir; kilitli (farklı ızgara) yüklemede nesne zemin üstüne kaldırılır. Sonra mevcut taşıma ve teslim aynen çalışır. |
| Test sahnesi | `Test_Excavation` (kurucu: `Atlantis → Build Test_Excavation Scene`): 32×16 m bölge. Sığ serbest alan (taban −0,6 m) ve derin özel alan (−2,5 m'ye kadar). Gömülü sandık, ikmal/güvenli dönüş, tortu boşaltma, alet istasyonu, işaret kazıkları ve tabela. `worldId = world.test_excavation`. Build'de `-atlantisScene Test_Excavation` ile açılır; geçersiz veya boş ad kayıt başlamadan çıkış yapar. |
| Kayıt | Şema 3, yalnız ekleme. `excavation` bloğu: değişen chunk'ların mm düşüşleri, tortu ve boşaltılan gram, kalan, son komut, açılmış nesneler. Doğrulama: ortak örnek kopyaları eşit, düşük örnek her içeren chunk'ta var, kütle değişmezi (eldeki + boşaltılan gram ile kalan, kazılmış hacme eşit; taşmaya dayanıklı). Eski alanlar 2→3'te aynen taşınır. İlk yeni yazımdan önce eski dosya `world.v2.json` olarak bir kez saklanır (yalnız yedek okunabiliyorsa yedekten). Kazı bölgesi olmayan sahne yüklediği bloğu geri yazar. Test_Traversal artık `world.test_traversal`; eski ortak kayıt senaryosu testle korunur. |
| Kapanış çökmesi | Release build'de D3D12 + Graphics Jobs (SplitJobs) + partikül yayımı, çıkışta `D3D12Core.dll` 0xc0000005 verdi: kazılı koşuların çoğunda çöktü; kazısız 0/7, D3D11'de 0/4, `-force-gfx-direct` ile 0/6. Windows için **Graphics Jobs kapatıldı** → 0/8 ve sonraki tüm koşular temiz. Oyun kodu kaynaklı olmadığı ölçümle ayrıldı. |

D01 doğrulama:
- EditMode 243/243 (15 yeni), PlayMode 158/158 (8 yeni: 7 kazı + 1 v2 kayıt). Şema 3 ve kayıt kimliği ayrımı için eski kayıt testlerinin beklentileri uyarlandı.
- `Builds/ATL-D01` build PASS.
- İzole smoke PASS: Test_Excavation iki açılış (ikinci açılış kazıyı ve gramları yükledi, 5,7 KB), Coral Gardens açılışı, hatalı/boş `-atlantisScene` exit 1. 0 hata; gerçek kayıt hash'leri değişmedi.
- Multiplayer NOT_RUN.

D01 performansı (1920×1080, Test_Excavation, aynı poz, 20 sn, vsync kapalı, RTX 3060 Laptop; minimum donanım değil; CPU/GPU ayrı Frame Timing build'inde, teslim build'inde bu ayar kapalı):

| Durum | Ort. FPS | %1 low | CPU ms | GPU ms | Draw call | Kazı / yenileme |
|---|---|---|---|---|---|---|
| Boşta | 764–814 | 439–496 | 1,23–1,28 | 0,84–0,86 | 83 | — |
| Tek chunk kürek | 743–803 | 419–475 | 1,25–1,32 | 0,85–0,87 | 84 | 35 darbe, yenileme ort. 0,53–0,59 ms, en kötü 0,86 ms |
| Sınırı geçen sürekli vakum | 725–792 | 414–459 | 1,26–1,36 | 0,85–0,89 | 84 | 248 tick, yenileme ort. 0,51–0,60 ms, en kötü 1,02 ms |

- 50 ms'yi aşan kare yok. 60 FPS hedefi bu cihazda büyük payla karşılanıyor.
- GC (Development build, "GC Allocated In Frame"): boşta ~10,3 KB/kare (mevcut HUD vb., kazıdan önce de var), tek chunk kürek ~10,3, sürekli vakum ~10,5 KB/kare. Kazı komutu tahsis yapıyor (liste/sözlük), etkisi küçük. Build'de GC toplama sayısı boşta ve kazıda aynı (~155–169 / 20 sn).
- Kayıt: 2 kazılmış chunk ile `world.json` 5,7 KB; yükleme (okuma + doğrulama + geri yükleme + mesh) 153–189 ms; kayıtsız açılış 1,3–2,0 ms.

V02 açılış takılması (kanıt):
- `-atlantisStartupProfile` ile her koşuda motor başlatması, ilk sahne yüklenmeden önce ~2,1 s sürüyor.
- İlk kare ~2,9 s (başlatma ve sahne yüklemesini içerir), ikinci kare ~0,7–0,8 s, sonrası ≤6 ms. Desen Coral Gardens ve basit sahnede, D3D12 ve D3D11'de aynı.
- Probun `startupStallMs` değeri (3,6–4,5 s) büyük ölçüde uygulama açılışıdır, oyun içi takılma değildir.
- Shader derlemesi olduğu kanıtlanmadı. İkinci karenin içeriği marker düzeyinde ayrılamadı (Development build'de ProfilerRecorder marker değeri döndürmedi).

Bağımsız inceleme (Codex `reviewer-f982c3`, Business; 3 tur, salt okunur):
- Tur 1: kritik 0, önemli 5 (çelişkili chunk kopyasıyla tortu tekrarı, geçersiz blok, kilitli yüklemede sandık, geçici engel, hatalı sahne argümanı), küçük 3.
- Tur 2: kritik 0, önemli 3 (64-bit taşma, kilitli yüklemede kayıtlı konum, değeri boş argüman).
- Tur 3: kritik 0, önemli 2 (kayıttaki 32-bit düşüşün taban kontrolünü aşması, `lastCommandId = long.MaxValue`).
- Tüm bulgular düzeltildi ve EditMode testleriyle kapsandı; tur 3'ün iki düzeltmesi üç tur sınırı nedeniyle reviewer'a geri gönderilmedi, Claude tarafından testle doğrulandı.

Açık: kullanıcı eğlence testi ve manuel kabul; kazı hissinin dengesi (yarıçap/derinlik/kapasite); Coral Gardens entegrasyonu (D03); tortunun eleme ve satışı (D02; kütle doğrulaması o zaman satılan gram sayacıyla genişletilmeli); `Dig` tahsislerinin azaltılması (ölçülen etki küçük).

## 13 | D01.1: kazı hissi ve ekipman farkı (28.11.2026)
D01 kullanıcı testinde kabul edilmedi (kürek 1/5, vakum 1/5, ses/efekt 1/5, kontrol 4/5). Şikâyet: tek darbede ~60 kg, iki alet aynı, kum garip. D01.1 uygulandı; kullanıcı yeniden değerlendirmesi bekleniyor, eğlence doğrulanmış sayılmaz.

| Konu | Karar / sonuç |
|---|---|
| Kök neden | HUD değil fizik. 500 mm ızgarada 1 mm düşüş 400 g; eski kürek 5 örnekten 81,6 kg isteyip 60 kg kapasiteye kırpılıyordu, vakum tick başına ~72 kg. İki alet de ilk hamlede depoyu dolduruyordu. |
| Izgara | Yalnız kazı bölgesinde **125 mm** (`ChunkCells` 32 → 4 m chunk, chunk başına aynı 33×33 maliyet). Test_Excavation 32×16 m = 8×4 chunk, `gridVersion` 2 (eski kayıt kilitli/bekleyen yoldan yüklenir). Coral Gardens ve dünya geneli değişmedi. |
| Kürek | r 0,28 m, azami merkez düşüşü 45 mm, 0,55 sn hareket, kazı 0,22 sn'deki temas anında; hedef **1,5 kg/darbe** (build ölçümü 1500/1500/1500 g). Hazırlıkta alet değişimi/menü/ölüm darbeyi iptal eder; oyuncu kilitlenmez. |
| Vakum | r 0,55 m, sığ (6 mm/tick), 0,05 sn tick, hedef **4,5 kg/sn** (build ölçümü 4496 g/sn). Nozüle akan partiküller (her kare güncel nozüle yönelir), motor + emiş döngüsü, titreşim; bırakma/menü/ölümde hemen durur. |
| Zemin | Yalnız alçaltan eğim sınırı (doğal çukur kenarı, kütle tam), yumuşak düşüş, yeni kum malzemesi. Aynı kazının etkilediği chunk'lar mesh + collider olarak aynı karede yayımlanır (dört chunk köşesinde dikiş yok). |
| Keşif | Sikke 60 mm (~40–54 kg kazı), sandık 65 mm (~121–143 kg), seramik 130 mm (~126–147 kg), yüzük 250 mm (~180–211 kg, ~3–3,5 çanta). Mevcut kurtarma sistemi; yeni ekonomi yok. 1,2 m derinlik eğim sınırıyla ~7,5 t gerektirdiği için reddedildi. |
| HUD | Alet adı, kg/kapasite çubuğu, engel nedeni. P6 hedef satırı yalnız Test_Excavation'da gizli. |
| Kısayollar | Birleşen yayın grubu sınırsız: oyuncu girdisi kare başına tek nişan noktası üretir (≤4 chunk); yalnız betikle tek karede çok noktaya kazı büyütür. Titreşim `Gamepad.current`'a gider (çoklu gamepad'de yanlış cihaz olabilir). |

Doğrulama: EditMode 247/247, PlayMode 162/162, `Builds/ATL-D01.1` build PASS, izole smoke PASS (Test_Excavation, yeniden yükleme 19 KB, Coral Gardens, hatalı sahne exit 1, çıkışta çökme yok), gerçek kayıtlar değişmedi, Graphics Jobs kapalı kaldı. Manuel başlatıcı kendi `TestKayit` klasörünü kullanır (eski grid-1 test kaydına dokunmaz).

Performans (1080p, aynı oturumda D01 build'i ile karşılaştırma, RTX 3060 Laptop): D01 boşta 682–786 FPS / 83 draw call; D01.1 boşta 724, kürek 743, vakum 721 FPS / 149 draw call, 50 ms üstü kare yok. Chunk yenileme ort. 0,56–0,59 ms, en kötü ≤1,0 ms. GC toplama 20 sn'de 122–127 (D01 142–161).

İnceleme (Codex `reviewer-1642fb`, 2 tur): tur 1 kritik 0, önemli 3 (köşe dikişi, HUD/planlayıcı yuvarlama farkı, eksik iptal/gerçek girdi testleri), küçük 2 (vakum tahsisleri, partikül hedefi) — hepsi düzeltildi. Tur 2 kritik 0, önemli 1 (sınırsız yayın grubu → kısayol olarak belgelendi), küçük 1 (titreşim cihazı → açık).

Açık: kullanıcı yeniden puanlaması; HUD'un 1440p gerçek build kontrolü (ekran 1080p, NOT_RUN); oynanış videosu NOT_RUN.

## 14 | D01.2: kazı hızı, iki profil ve görsel ilerleme (28.11.2026)
D01.1 kabul edilmedi (kürek/vakum/zemin/keşif/görsellik/merak 1/5; ses, kontrol, HUD 4/5): "5–6 boşaltmaya rağmen zeminde çok az ilerleme". D01.2 uygulandı; kullanıcı iki profili oynayıp karşılaştırmadan kabul sayılmaz.

| Konu | Karar / sonuç |
|---|---|
| Kök neden | Gerçekçi 1600 kg/m³: kürek darbesi 0,94 L (~3,8 mm), vakum 2,8 L/sn (~3 mm/sn), 60 kg çanta yalnız 37,5 L. Eski eğim sınırı tek noktada kazıyı 18,6 cm'de (kürek) durduruyordu. Ayrıca yumuşak normaller + derinlik koyulaşması çukuru bulanık bir lekeye çeviriyordu. |
| Efektif yoğunluk | Kütle = gerçek üçgen hacmi × profilin oyun yoğunluğu. Muhasebe aynı (tamsayı gram, kalan, kütle değişmezi); kayıt profil kimliği ve yoğunlukla doğrulanır, farklı profilin kaydı uygulanmaz. |
| Profil A Dengeli | 200 kg/m³, 200 kg = 1.000 L; kürek r 0,45 m, 8 L/darbe, 0,80 sn; vakum r 0,55 m, 10 L/sn; eğim sınırı 125 mm/kenar. |
| Profil B Arcade | 150 kg/m³, 315 kg = 2.100 L; kürek r 0,46 m, 20 L/darbe; vakum r 0,60 m, 25 L/sn; eğim 165 mm/kenar. |
| Seçim ve kayıt | `-atlantisDigProfile A|B` (geçersiz → exit 1, kayıt yazılmaz); kayıt kimliği `world.test_excavation.a/.b`; duraklat menüsünde profil satırı kaydedip yeniden yükler, kaydedilemeyen oturumda ayrı bir karede ikinci onay ister. `Builds/ATL-D01.2/Kazi_Profil_A_Dengeli.cmd`, `Kazi_Profil_B_Arcade.cmd`. |
| Görsel | Render mesh üçgen başına düz normal (Low Poly faset), collider indeksli mesh olarak ayrı; aynı yükseklik örnekleri ve bölme. Parlak kenar, kademeli ıslak kum tabanı, daha küçük ve kısa ömürlü toz. Eğim sınırı mesh'in çapraz kenarını da mesafesine göre sınırlar. |
| Keşif | Sikke ve sandık başlangıca bakan alanda, işaretli. |
| Ölçüm araçları | `-atlantisDigProbe shovel|vacuum|discovery` (hacim, çukur genişliği/derinliği, ilk açığa çıkış, boşaltma); `-atlantisCapture <ad> <fps> <sn> -atlantisCaptureFixed` yalnız oyun görüntüsü PNG karesi (kayıt kökü altında). |

Build ölçümü (1080p):

| | A | B |
|---|---|---|
| Kürek 1/5/10 darbe | 8/40/80 L; derinlik 2,5/10,2/17,0 cm; genişlik 0,25/0,75/0,88 m | 20/100/200 L; 6,0/20,0/30,9 cm; 0,5/1,0/1,25 m |
| Vakum 5/15/30 sn | 50/150/300 L; 9,7/22,3/35,1 cm; 1,0/1,0/1,5 m | 126/376/751 L; 16,5/35,3/54,7 cm; 1,25/1,5/2,0 m |
| Sikke ilk açığa çıkış (kürek/vakum) | 12,3 / 17,1 sn | 12,3 / 18,2 sn |
| Sandık ilk açığa çıkış | 44,3 / 50,3 sn | 41,1 / 48,8 sn |
| İlk keşiflere kadar boşaltma | 0 | 0 |
| Chunk yenileme ort./en kötü | 0,84–0,90 / 2,3 ms | 0,95–0,97 / 2,2 ms |

FPS ölçüm sırasında makine yavaştı (Coral Gardens aynı oturumda 330 FPS, önceki oturumda 499–559); Test_Excavation 423–500 FPS, aynı oranda. Faset mesh chunk yenilemesini ~0,5 → ~0,9 ms artırdı (bütçe içinde). Draw call 149 → 163.

Doğrulama: EditMode 258/258, PlayMode 168/168, `Builds/ATL-D01.2` build PASS, izole smoke PASS (iki profil, Coral Gardens, hatalı profil/sahne exit 1), gerçek kayıtlar değişmedi. Önce/sonra görüntüleri ve kare dizileri `Builds/Reports/D01.2`.

İnceleme (Codex `reviewer-1da402`, 2 tur): tur 1 kritik 0, önemli 3 (kaydedilemeyen oturumda profil değişimi, kayıt kökü link sertleştirmesi, çapraz kenar eğimi), küçük 2. Link sertleştirmesi kapsam dışı (yerel tanı aracı); diğerleri düzeltildi. Tur 2 kritik 0, önemli 1 (aynı karede çift onay → kare kontrolüyle düzeltildi), küçük 2 açık (FPS-probu tek başına HUD tuş ipucu; render-mesh sınır testi).

Açık: kullanıcı A/B karşılaştırması; video dosyası yok (yalnız PNG kare dizisi); 1440p HUD gerçek build NOT_RUN.

## 15 | D01.3: kazı ekipmanları ve kullanım (28.11.2026)
D01.2 geri bildirimi: B Arcade tercih edildi; kürekte sürekli tıklamak yorucu; vakum yavaş; farklı işlevli yeni ekipman isteniyor. Sayısal puan verilmedi. D01.3 uygulandı; kullanıcı denemeden kabul sayılmaz. Ekipman taslağı GDD 03'e "kullanıcı onayı bekliyor" olarak eklendi.

| Konu | Karar / sonuç |
|---|---|
| Profil | B Arcade varsayılan (argümansız açılış B). A seçilebilir; `.a`/`.b` kayıt kimlikleri, yoğunluklar ve grid sürümü aynı, eski kayıtlar yüklenir. |
| Kürek | Bas: tek animasyonlu darbe. Basılı tut: darbe animasyon döngüsüyle sürer, kazı her darbenin temas anında. Bırakınca mevcut darbe biter, yenisi başlamaz. Menü, ölüm, alet değişimi temas öncesi darbeyi iptal eder. B 20 L/darbe. |
| Vakum | B: 60 L/sn, r 0,92 m, tick başına en çok 12 mm; A karşılaştırma için 10 L/sn kaldı. B kapasitesi 450 kg / 3.000 L (~50 sn sürekli vakum). |
| Basınçlı su | Basılı tut. Nişan yönünde uzun (1,10 m × 0,605 m) sığ ayak izi, tick başına 5 mm, yüzeyden en çok 85 mm. Tortu envanterine eklemez; `dispersedGrams` sayacı ayrı tutulur. Kütle değişmezi: (eldeki + boşaltılan + dağıtılan)·6e6 + kalan = kazılan hacim payı; eski kayıtlarda alan 0. |
| Hidrolik matkap | Basılı tut, r 0,34 m, 8 L/sn hedef, tick başına 16 mm. Örnek başına sert katman üstü (`hardTopMm`): kürek, vakum, su bunun altına inemez ("Sert zemin — matkap gerekir"), yalnız matkap iner; moloz dağıtılan sayılır. Kırılabilir kaya engelleri (12/10/8 HP; sert katman eserinde ayrı 8 HP kapak), kısmi hasar ve kırılan kimlikler kaydedilir. |
| Eser koruma | Matkap ve su, yere oturmuş yükün destek üçgenlerini kesmez (önizleme ve uygulama); havadaki/taşınan yük alttaki zemini kilitlemez. |
| Erişim | Dört alet ücretsiz; istasyon ve `R` / sağ çubuk tıklaması ile döngü. HUD: alet adı, bas/tut ipucu, toplanan/kapasite veya dağıtılan tortu, engel nedeni. |
| Test sahnesi | İşaretli yumuşak kum (sikke/sandık), yüzey temizleme (ince kabuk altında batık kalası ve yüzük), sert zemin (sert katman eseri, kaya örtülü sikke) bölgeleri. |
| Kayıt doğrulama | Aynı düzende bilinmeyen kaya kimliği, HP'ye ulaşan kısmi hasar ve kapağı sağlamken açık işaretli eser reddedilir; kaya alanı olmayan eski kayıtlar geçerlidir. |

Build ölçümü (1080p, 10 sn sabit nokta, `-atlantisDigProbe compare`):

| Alet (B) | Yumuşak kum | Sert zemin |
|---|---|---|
| Kürek | 260 L, 39 kg toplanan, 1,25 m × 36 cm | 3,5 cm'de durur (9 engel) |
| Vakum | 600 L, 90 kg, 2,13 m × 31,5 cm | 3,5 cm'de durur |
| Su | 166 L dağıtılan (24,9 kg), 2,0 m × 8,5 cm | 3,5 cm'de durur |
| Matkap | 71 L dağıtılan, 0,5 m × 46,6 cm | aynı (sert katmanı geçer) |

A: kürek 104 L, vakum 100 L, su 166 L, matkap 58 L. Yüzey eseri suyla 0,56 sn, sert katman eseri matkapla 3,24 sn yüzey açıklığı. B vakum 5/15/30 sn: 303/903/1.803 L, 18,6/41,9/60,0 cm; sikke 12–14 sn, sandık 32–41 sn, ilk keşiflere kadar 0 boşaltma.

Performans (aynı makine durumu, Coral Gardens 497 FPS): boşta 757 FPS, sürekli B vakumu 660 FPS (D01.2: 645–706 / 689–713), draw call 163 → 200. Chunk yenileme ort. 0,74 ms, en kötü 1,44 ms; en kötü kare toplamı 5,5 ms (4 chunk).

Doğrulama: EditMode 268/268; PlayMode tam regresyon 173/174 son koşu (kalan tek hata zamanlamaya duyarlı koruma testi; düzeltildi, kazı grubu 23/23); Coral Gardens tablet testi kararsız (arka plan Editor'de zaman aşımı, tekrarda geçer, D01.2'de de görüldü). `Builds/ATL-D01.3` build ve izole smoke PASS; gerçek kayıtlar değişmedi.

İnceleme (Codex `reviewer-192669`, 2 tur): tur 1 kritik 0, önemli 3 (eski kayıtla sert katman eserinin matkapsız açılması, kaya/açıklık kayıt doğrulaması, suyun yerdeki eseri oynatması), hepsi düzeltildi. Tur 2 kritik 0, önemli 2: (a) gelecekte düzen değişip yeni kapak eklenirse daha önce açılmış ama alınmamış eser kilitli kalabilir — açık risk, şu an böyle bir kayıt yok; (b) koruma sınırı çapraz açıda fazla korumacı ve taşınan yük alttaki zemini kilitliyordu — dikey ayrım düzeltildi, çapraz fazla koruma `shortcut` olarak belgelendi (güvenli kesimi bazen reddeder, güvensize izin vermez). Küçük açık: kaya kırma yolu destek kontrolü yapmıyor; matkap probu kapak altını doğrudan kesiyor.

## 16 | D01.4: sadeleştirilmiş Arcade kazı, profil C (29.11.2026)
D01.3 geri bildirimi (6/6 manuel PASS, kabul yok): kürek 3/5, vakum 1/5, su 3/5, matkap 2/5, çeşitlilik 1/5, hız 2/5, zemin 2/5; ses/efekt ve HUD/kontrol 4/5. "Kum fazla gerçekçi; kumun gittiğini hissetmek istiyorum; vakum çok az çekiyor; aletler aynı fırçanın hız varyasyonu gibi." D01.4 uygulandı; kullanıcı denemeden kabul sayılmaz.

| Konu | Karar / sonuç |
|---|---|
| Model | Yeni varsayılan **profil C "Basit Arcade"**: kütle hedefi yerine her alet kendi maskesini zemine doğrudan basar (yalnız alçaltır, taban ve sert üst sınırına kıstırılır). Muhasebe aynı kesinlikte; iç birim 1 = 1 mL (yoğunluk zorunlu değil), HUD litre gösterir. Stok 20.000 L. Kayıt `world.test_excavation.c`, C grid sürümü 3 (eski C verisi bekler, kazı kilitli); A/B (sürüm 2, `.a/.b`) değişmedi. |
| Eğim | C'de kapalı (kasıtlı): keskin dikey Low Poly duvarlar. A/B eğim kuralları aynı. |
| Kürek | Basılı tutunca ritmik; her darbede 0,45 m yuvarlak lokma, merkez 180 mm, 0,8 sn döngü. |
| Vakum | r 1,4 m düz tabanlı disk, tick başına 2 mm, 20 Hz, 550 mm sınır: ~250 L/sn, 1 sn'de 6,3 m²; hareketle kesintisiz iz. |
| Su | 2,0 × 0,8 m yönlü şerit, tick başına 30 mm, toplam 40 mm sınır: derin çukur yok; tortu dağıtılır. |
| Matkap | Sert katman 0,5 m tam karolara hizalı (yarı açık aralık); çatlak 0,30 / 0,70 sn, kırılma 1,10 sn'de karonun tamamı 300 mm düşer (75 L dağıtılır). Yalnız tam sert karo çatlar. Kayıt doğrulaması yarım kırılmış karoyu reddeder. Aynı karede bırak-bas yeniden başlatır. |
| Görsel | Kazılmış taban koyu (ıslak kum) tonla doğal yüzeyden ayrılır; toz az. |
| Test sahnesi | Dört alet için etiketli yan yana test noktası, aynı sabit kamera kadrajı, erken gömülü nesneler. |
| Kararsız testler (kök neden) | Input System 1.18, Editor yeniden odaklanınca her cihazdan senkron ister ve senkronlanamayan sahte test cihazlarını sıfırlar; tablet testindeki tek `W` ve matkap testindeki RT basılı tutması kayboluyordu. Test fixture'ları kendi sahte cihazları için `RequestSyncCommand`'ı başarılı yanıtlar (yalnız test asmdef'inde unsafe). Kanıt: koşu sırasında 20 zorlanmış odak değişimiyle tam PlayMode 181/181. Traversal teardown'ı girdi durumunu dosya silmeden önce geri yükler. |

Build ölçümü (1080p, profil C, sabit nokta; 1 / 10 / 20 sn):

| Alet | Hacim | Alan > 2 cm | En derin |
|---|---|---|---|
| Kürek | 19 / 84 / 84 L | 0,20 / 0,23 m² | 18 / 60 / 60 cm (taban) |
| Vakum | 251 / 2.506 / 3.446 L | 6,26 / 6,81 / 6,83 m² | 4 / 40 / 55 cm (taban) |
| Su | 74 L (1 sn'de katman sınırı) | 1,86 m² | 4 cm |
| Matkap | 0 → 75 L (1,1 sn kırılma) | 0,36 m² | 30 cm |

Vakum ilk saniyede küreğin ~13 katı hacim ve ~31 katı alan. Keşif: sikke 1,1 sn (kürek) / 5,5 sn (vakum), sandık 9,9 / 6,0 sn, 0 boşaltma. Chunk yenileme ort. 0,85 ms, en kötü kare 4,0 ms (2 chunk). FPS: C boşta 654–699, vakum 656–677, B boşta 688; Coral Gardens 412–439; draw call 242 (B 200).

Doğrulama: EditMode 284/284, PlayMode 181/181 (odak değişimleriyle), Traversal 11/11 son düzeltme sonrası; `Builds/ATL-D01.4` build ve izole smoke PASS (C, B, Coral Gardens, hatalı profil exit 1), gerçek kayıtlar değişmedi. Görüntüler `Builds/Reports/D01.4` (aynı kadraj; kürek/vakum 0/1/5/10/20 sn, su 0/1/5, matkap 0/1).

İnceleme (Codex `reviewer-241daa`, 2 tur): tur 1 kritik 0, önemli 3 (C eğim ayarı etkisiz → kasıtlı kapalı; yarım matkap karoları; yarım karoyu kabul eden kayıt) düzeltildi. Tur 2 kritik 0, önemli 1 (teardown sırası) düzeltildi; küçük açık: Traversal'ın kendi cihazları senkron korumasının dışında, profil değişim testi C grid sürümünü sabitlemiyor.

## 17 | D01.5: yumuşak kum (29.11.2026)
D01.4 geri bildirimi: profil C tercih edilen temel. Kürek 3/5, vakum 4/5, su 2/5, matkap 2/5, çeşitlilik 2/5, hız 3/5, zemin 2/5, ses/efekt 3/5, HUD/kontrol 3/5, keşif 3/5. "Kum keskin biçimde kaldırılıyor; performansı bozmadan pürüzsüz ve doğal kazı." D01.5 uygulandı; kullanıcı denemeden kabul sayılmaz. Değişiklikler yalnız profil C'de; A/B (faset, grid 2) aynı.

| Konu | Karar / sonuç |
|---|---|
| Fırça | Yumuşak kum maskelerine smoothstep kenar bandı: kürek 250 mm (lokma kenarında ortalanmış), vakum 375 mm (tam derinlikli 1,4 m diskin dışında), su 250 mm. Merkez derinlikleri aynı (kürek 180 mm/darbe, vakum 2 mm/tick, su 30 mm/tick, 40 mm sınır). Eğim sınırı geri gelmedi. Matkap karo davranışı değişmedi. |
| Alt-mm birikim | Bant dışındaki çok küçük istekler her tick'te sıfıra yuvarlanıyordu; artık her örnek kendi kesirli kalanını taşır ve kaydeder (`ExcavationSaveData`). Muhasebe yalnız uygulanan tamsayı düşüşleri sayar; dönüşümlü nişanda bile birikim 1 mm içinde. |
| Normaller | C render mesh'i indeksli, merkezi fark normalleri paylaşılan ızgaradan (komşu chunk örnekleri dahil): geometrik ve ışık dikişi yok. Collider ayrı indeksli mesh. |
| Akıcı oturma | Yalnız görsel: yayımda render yükseklikleri 110 ms'de yeniye yaklaşır (profil değeri, 0 kapatır). Collider her yayında son yüksekliklerle bir kez pişer; render ≥ collider, en çok 180 mm fark. Yalnız kirli dikdörtgen ve normal bağımlılıkları yeniden hesaplanır; chunk başına tek ara bellek yüklemesi. Matkap karosu anında düşer. |
| Mesh başlatma | `MeshCollider`, render mesh atanmadan önce kendi dolu mesh'iyle eklenir (aksi halde başlatılmamış ara belleği okuyup NaN köşe hatası veriyordu). |
| Ölçüm araçları | `sweep` probu (vakum 6 m, dört chunk köşesinden), FPS probunda `p99FrameMs`, FPS probu etkin kazı probu raporlayana dek (en çok 5 sn) çıkışı erteler; capture marks 0 sn karesini bekler. Testlerdeki build koşuları oyun sesi kapalı yapılır (süreç başına Windows ses oturumu susturma). |

Build ölçümü (1080p, C, sabit nokta; 1 / 10 / 20 sn): kürek 31 / 179 / 197 L (D01.4: 19 / 84 / 84), alan 0,33–0,46 m²; vakum 317 / 3.175 / 4.607 L, 7,9–9,8 m² (D01.4: 251 / 2.506 / 3.446 L, 6,3–6,8 m²); su 80 / 93 L, 2,0–2,3 m², 4 cm; matkap 1,1 sn'de karo, 75 L. Sweep: 317 L/sn, render geçişi ort. 0,18 ms / en çok 0,55 ms kare başına (ilk sürümde 7,47 ms), collider pişirme ort. 0,62 ms / en çok 1,04 ms, en kötü yenileme karesi 4,05 ms (4 chunk).

Performans (aynı oturumda dönüşümlü, 1080p): D01.4 boşta 640–698 / vakum 675–702 FPS; D01.5 boşta 663–681 / vakum 600–635 FPS, p99 ≤ 4,2 ms. Vakumda ~%10 maliyet (daha fazla kesim ve geçiş), 60 FPS hedefinin çok üstünde. Not: aynı gün başka bir ölçüm penceresinde makine Unity Editor ve tarayıcı yükü altında 24–60 FPS'e düştü (D01.4 de aynı); o koşular karşılaştırmada kullanılmadı.

Doğrulama: EditMode 291/291, PlayMode 185/185, `Builds/ATL-D01.5` build PASS, izole smoke (C, Coral Gardens, hatalı profil exit 1) PASS, kullanıcının D01.2/D01.3/D01.4 test kayıtları (A, B, C) uyarısız yüklenir, gerçek kayıtlar değişmedi. Görüntüler `Builds/Reports/D01.5` (dört alet, 0/1/5/10/20 sn; D01.4 karşılığı `Builds/Reports/D01.4`).

İnceleme (Codex `reviewer-411238`): tur 1 kritik 0, önemli 2 (vakum bandının dış kısmı hiç kesmiyordu; FPS probu sweep raporundan önce çıkabiliyordu) düzeltildi. Tur 2 kritik 0, önemli 1 (dönüşümlü nişanda yuvarlama yanlılığı) → örnek başına kalan ile düzeltildi; ayrıca lead'in bulduğu NaN collider gerilemesi düzeltildi. Tur 3 kritik 0, önemli 1 (kapasite kırpılan vakum tick'inde kalanın iki kez harcanması) ve küçük 1 (A/B kayıtlarında kalan kabulü) düzeltildi; son yamadan sonra EditMode 295/295, PlayMode 185/185, build ve smoke PASS. Üç inceleme turu doldu, son yama reviewer'a geri gönderilmedi.

Açık: kullanıcı denemesi; tepeden bakışta yumuşak çukurun derinlik algısı zayıf ve vakum kenarında grid kaynaklı hafif basamak görünebilir; D02.0 Coral Gardens entegrasyon planı `docs/ATL-D02.0_Entegrasyon_Plani.md` (uygulama başlamadı).

## 18 | D02.0: okyanus entegrasyonu — Kumlu Gömü Alanı (29.11.2026)
D01 kapandı (kullanıcı: pürüzsüzlük 4/5, kürek 3/5, vakum 3/5, hız 4/5, görsel tatmin 4/5; ekipman kalitesi D03'te). D01.1–D01.5 push edildi (`7bf050d`). D02.0 teknik entegrasyon, kayıt ve performansla sınırlı; mineral ekonomisi D02.1. Kullanıcı denemeden kabul sayılmaz. Plan: `docs/ATL-D02.0_Entegrasyon_Plani.md`.

| Konu | Karar / sonuç |
|---|---|
| Yama | `excavation.coral_gardens.west_cache`, yerleşim revizyonu 1. 16 × 16 m profil C yaması, X [-92, -76], Z [-47, -31], 4 × 4 chunk (4 m, 125 mm örnek). Terrain korunur; delik hücreleri `(464, 487, 10, 10)` (1,953125 m). Delik kenarını yama kenarına bağlayan kendi collider'ı olan kazılamaz geçiş şeridi; yama sınır halkası Terrain yüksekliğine sabit, şerit Terrain normal ve katman rengini kullanır. Kurucu `CoralGardensExcavationBuilder` tekrarlanabilir; yama taşınırsa eski hücreleri kapatır. |
| Zemin sorgusu | Tek `Seabed` sorgusu: yayımlanmış yama collider'ı → şerit → Terrain. `WorldBoundary`, kurtarma çantası, yük oturması ve FPS probu bunu kullanır. Aletler yama sahibini ilk katı vuruştan çözer; yalnız kayıtlı chunk collider'ları kazı zemini sayılır. |
| Korunan yapılar | Yamaya taşan katı yapı ayak izlerinin altında taban yüzeye sabitlenir (bir örnek pay); mevcut yük destek koruması sürer. |
| Yük oturması | Kazı zemininde (chunk + şerit) ayak izi taraması; güverte, raf, kaya ve Terrain'de eski filtreli merkez ışını. Dar kesimde kenar sandığı tutar, tüm ayak izi kazılınca sandık iner; batık bölmesi yanında bırakılan sandık güvertede kalır. |
| Ortak tortu | Oyuncu düzeyinde tek stok (`playerStates[0].sediment`: taşınan, boşaltılan, dağıtılan). Bütün yamalar başlangıçta bu stoku bağlar; tutarsız bağlama kaydı reddeder. Gemiye geçici tortu boşaltma noktası (dış güverte kenarı). |
| Şema 4 | `excavationRegions` (bölge kimliği, yerleşim revizyonu, chunk deltaları, açılma, bölge kütle defteri). İlk şema 4 yazımında `world.v3.json` saklanır. Uyuşmayan bölge bekletilir ve yalnız o bölge kilitlenir. Şema 3 tek blok listeye taşınır; bloksuz kayıt temiz yamayla açılır; şema 3 bloğunda `sedimentGrams`/`depositedGrams` zorunlu (eksikse yedekten yüklenir). Yükleme sırası: deltalar → collider yayımı → açılma → `SalvageWorld`. |
| Eski ganimet | Önbellekteki beş ganimet `salvageId`'lerini koruyarak fiziksel gömülü nesne olur, metal dedektörüyle bulunur. Eski E-tümsekleri emekli edilir; kimlikleri kayıt doğrulamasında geçerli kalır. Kısmi iş puanı kalan gömülme derinliğini `1 − tamamlanan/gereken` oranında azaltır; tamamlanmış tümsekte ganimet açık kalır; alınmış/satılmış ganimet geri gelmez, taşınmış eski sandık kayıtlı yerinde kalır. |

Ölçüm (build, 1080p, oyun sesi kapalı, aynı oturumda D01.5 ile dönüşümlü, iki geçiş):

| Nokta | D01.5 (öncesi) | D02.0 (sonrası) |
|---|---|---|
| Başlangıç | 520–605 FPS, p99 2,5–3,6 ms, 663 draw call | 522–537 FPS, p99 3,3–3,8 ms, 671 |
| Kumlu Gömü Alanı | 462–479 FPS, p99 3,9–4,0 ms, 512 | 436–444 FPS, p99 3,8–3,9 ms, 570 |
| Batık çevresi | 431–439 FPS, p99 4,0 ms, 978 | 431–435 FPS, p99 3,9 ms, 984 |

Okyanusta kazı: vakum 317 L/sn, 10 sn'de 3.175 L / 9,6 m²; sürekli vakum 494 FPS, p99 3,4 ms; yama içi sınır boyunca vakum 482 FPS, p99 4,2 ms, collider ort. 0,51 ms / en çok 1,14 ms, en kötü yenileme karesi 2,9 ms (4 chunk), render geçişi en çok 0,40 ms/kare; yönetilen yığın ~8,4 MB (öncesiyle aynı düzey). Kürek okyanusta 110 cm tabana iner. Kumlu alanda ~%6 FPS ve +58 draw call maliyeti; 60 FPS hedefinin çok üstünde. CPU/GPU ve GC/kare ölçülmedi (Development build alınmadı); p99 ve yönetilen yığın raporlandı.

Migration doğrulaması (gerçek kaydın kopyası, şema 3 → 4): `world.v3.json` gerçek orijinalle birebir aynı; bakiye 25, 4 yükseltme, canlılar, keşifler, ipuçları, POI durumları, kurtarılmış 8 eşya ve iki kısmi kazı korundu (yalnız liste sırası farklı); ikinci açılış `LoadedMain`. Gerçek kayıtlar değişmedi.

Doğrulama: EditMode 303/303, PlayMode 192/192 (yeni: yama ışınları ve kapsül geçişi, dört alet + gemi boşaltma, ikinci yama ve yapı sabitleme, eski önbellek migration'ı, dedektör + tek ganimet, bölme yanı güverte, dar/tam kesim oturma), `Builds/ATL-D02.0` build, izole smoke (okyanus, Test_Excavation, hatalı sahne exit 1). Görüntüler `Builds/Reports/D02.0` (dört alet, okyanus, 0/1/5/10/20 sn).

İnceleme (Codex `reviewer-b7ffec`, 3 tur): tur 1 kritik 0, önemli 4 (eksik alanlı şema 3 kaydının yedeğe düşmemesi, çukur kenarına gömülen sandık, ortak stoka bağlanmayan ikinci yama, mesh dekorun kazı zemini sanılması) düzeltildi. Tur 2 kritik 0, önemli 2 (ayak izi taramasının her sahnede uygulanması, batık bölmesinin güverteyi gizlemesi) düzeltildi. Tur 3 kritik/önemli 0; küçük açık: sonradan etkinleşen yama kaydı bozabilir (şu an yok), kurucu sahne kaydı başarısız olursa delik/şerit varlıkları sahneden önce yazılmış kalır.

Açık: kullanıcı denemesi; yamanın uzak LOD/basemap geçişinde görsel dikiş ve yakın açıda kenar görüntüsü gerçek oyunda kontrol edilmeli (otomatik görüntüler yakın ve tepeden); su altı sis/kostik çukur kontrastını düşürüyor.

## 19 | D02.1: tortu, eleme ve mineral ekonomisi (30.11.2026)
D02.0 kullanıcı tarafından kabul edildi (ayrıntılı manuel test sonucu verilmedi) ve push edildi (`ae7cb6d`). D02.1 uygulandı; kullanıcı denemeden kabul sayılmaz. Değerler geçici denge hipotezidir.

| Konu | Karar / sonuç |
|---|---|
| Tekne deposu | Gemideki boşaltma noktası tortuyu yok etmez; 800 L ham tortu deposuna aktarır. Oyuncu kapasitesi (20.000 L) ayrı. Depo doluysa sığan kısım aktarılır, kalan oyuncuda kalır. Muhasebe: kazılan = taşınan + tekne deposu + işlemde + işlenmiş + dağıtılan (+ eski boşaltılan). |
| Mineraller | Veri odaklı tanımlar (`Content/Data/Excavation/Mineral_*`): bakır, gümüş, altın, yakut, antik sikke; fiyat, nadirlik, Low Poly şekil ve renk. Bölge dağılımı `Distribution_WestCache` (%80 atık). Sonuç, dünyaya özgü tohum + parti başlangıç ofsetinden hesaplanır; kayıt yüklenerek yeniden çekilemez (yükleme sırasında yeniden hesaplanıp doğrulanır). |
| El eleği | Ücretsiz, gemide. Tek etkileşimle 30 L yüklenir, 4 sn kendiliğinden elenir (sallanan tepsi, kum akışı, ses), değerliler tepside fiziksel parça olarak görünür, tek etkileşimle bankaya alınır. Başlamış parti oyuncu uzaklaşsa da oyun süresiyle biter; iptal/iade yolu yok. |
| Yıkama oluğu | 70 karşılığında mevcut yükseltme mağazasından alınır. 300 L, 14 sn, tek yükle-başlat; su akışı ve toplama kutusu. Yalnız oyun çalışırken ilerler (duvar saati yok). |
| Satış | Mevcut `OperationEconomy` ve terminal; mineraller ortak bakiyeye satılır, ham kum satılmaz. |
| Kayıt | Şema 5: tekne deposu, bölgesel tortu, tohum ve işlenen hacim sayaçları, iki istasyonun partisi ve geçen süresi, toplanmamış çıktı, istasyon başına son toplanan parti numarası; oluk sahipliği yükseltme kaydında. İlk şema 5 yazımında `world.v4.json` saklanır. Doğrulama: depo ve parti kapasitesi, süre, ayrılmış hacim aralıkları, çıktıların tohumdan yeniden hesaplanması, tekrar toplama reddi; bozuk ana kayıtta geçerli yedek yüklenir. Sonradan oluşturulan kazı alanı kayıtlı oturumda kilitlidir (D02.0 küçük bulgusu). Kurucu sahne kaydı başarısız olursa delik/şerit varlıklarını geri yükler. |
| Dondurulmuş ayarlar | Doğrulayıcı kayıtlı partileri güncel varlıklarla karşılaştırdığı için şema 5'in eleme süresi, kapasite ve verimleri bu sürümde sabittir; yeniden dengeleme için işleme kuralı sürümü gerekir. |

Geçici denge (dağılım ortalaması, ham tortu başına): bakır 50 adet/1.000 L × 8, gümüş 20 × 16, altın 6 × 38, yakut 2 × 75, antik sikke 1 × 105 → ~1,08 para/L. Build ölçümü (`-atlantisSedimentProbe 420 4`): 420 L kazı 1,3 sn; 4 elek partisi (120 L) satışı 134 → oluk 70'e alındı (64 kaldı); oluk partisi (300 L) satışı 254–472 (tohuma bağlı); toplam ~32 sn oyun süresinde 423–536 bakiye. Muhasebe tam: 428.421 g = 8.421 ham + 420.000 işlenmiş. Kazı + tekneye gidiş-dönüş dahil tahmin: elekle ~228/dk, olukla ~314/dk; ilk oluk ~1–2 dk içinde alınabilir.

Performans (1080p, oyun sesi kapalı, D02.0 ile dönüşümlü): başlangıç 446/389 → 443/367 FPS, kumlu alan 379/328 → 366/314 FPS (makine yükü iki geçiş arasında dalgalandı; aynı geçişte fark ≤ %4), +3 draw call; tam döngü koşusu 362–374 FPS, p99 ≤ 4,7 ms.

Doğrulama: EditMode 322/322, PlayMode 194/194 (tam döngü: kazı → tekne → elek → satış → oluk satın alma → oluk → yeniden yükleme, tekrar toplama/satış engeli), `Builds/ATL-D02.1` build, izole smoke (okyanus, yeniden yükleme, Test_Excavation, hatalı sahne exit 1), kopyalarda migration (D02.0 test kaydı 4→5 `world.v4.json`; gerçek kayıt 3→5, bakiye/yükseltme/kurtarılmış eşya korunur), gerçek kayıtlar değişmedi. Görüntüler `Builds/Reports/D02.1` (elek çalışırken/hazır, oluk çalışırken/hazır).

İnceleme (Codex `reviewer-b099df`, 2 tur): tur 1 kritik 0, önemli 2 (sonradan açılan kazı alanı kaydı bozabilir; anlamsal olarak bozuk parti 8.000.000 para ürettirebilir) düzeltildi. Tur 2 kritik 0, önemli 1 (ikinci yama testi yeni kilide takılıyordu) test düzeltildi; küçükler (bayat parti tekrar toplama, ayarların dondurulması, probun disk doğrulaması) kapatıldı. Lead: `SedimentStationEffects` içinde Unity sahte-null'a karşı `?.` yerine açık `!= null`.

Açık: kullanıcı denemesi (eleme hissi, denge); D03.0 ekipman kalitesi.

D02.1 kapanışı (30.11.2026): kullanıcı manuel testte her şeyin çalıştığını bildirdi (ayrıntılı sonuç verilmedi). Son doğrulama: EditMode 323/323, PlayMode 194/194 (e37e020 sonrası), build PASS, reviewer 2 tur kritik 0. **Açık risk — ekonomik denge:** oyuncu tortu kapasitesi (20.000 L) ile tekne deposu (800 L) ve eleme hızları (el eleği 30 L/4 sn, oluk 300 L/14 sn) arasında büyük fark var; bir kazı turu tekne deposunu defalarca doldurur, işleme darboğazı ve kazanç/dk dengesi oyuncu testiyle ölçülmedi. Şema 5 işleme ayarları dondurulmuş olduğundan yeniden dengeleme işleme kuralı sürümü gerektirir (D03.1).

## 20 | D03.0: ekipman genişletmesi (30.11.2026)
D02.1 kullanıcı manuel testiyle kabul edildi ve push edildi (`81dd1cc`). D03.0 uygulandı; kullanıcı denemeden kabul sayılmaz. Kalıcı satın alma dengesi D03.1'de.

| Alet | Davranış ve Coral Gardens kullanım noktası |
|---|---|
| Kürek, vakum, su, matkap | Yeni Low Poly birinci şahıs modelleri ve duruşları; vakumda hortum nabzı ve yükselen motor perdesi, suda sürekli akış ve çarpma köpüğü, matkapta güçlü titreşim ve parça patlaması. Profil C maskeleri, hacimler, pürüzsüz kum ve tortu muhasebesi değişmedi. |
| Metal dedektörü | Mevcut sistem; eski tümsek ve fiziksel gömülü metal. Yaklaştıkça çubuk yükselir, bip aralığı 1,1 sn → 0,12 sn, perde yükselir. Örnek: Batı önbellek sikkesi (−82, −36). |
| Zemin tarayıcı | 12 m koni, 3 sn bekleme, en çok 4 iz 5 sn görünür; iz yalnız metreye yuvarlanmış konum, boyut sınıfı ve derinlik bandı verir, kimlik vermez. Gömülü tümsek istemi kazılana dek geneldir. Örnek: Batı önbellek sandığı (−80, −43). |
| Manyetik toplayıcı | 3,8 m içindeki açıktaki küçük metali 5 m/sn çeker ve mevcut envanter yolundan bir kez toplar; gömülü veya ağır nesneyi çekmez. Hurda alanı (−43, −65) çevresi. |
| Metal kesici | `CuttableBarrier`: 2,7 m içinde 2,4 sn kesme, ilerleme çubuğu, kıvılcım ve ses; açılınca ızgara gizlenir, arkasındaki sikkeye ulaşılır. Ticaret batığı ambarı. |
| Halatlı çekici | 4 m içinde bağlanır, toplam 2 m/sn hız bütçesiyle sürükler, yüzme hızını 1,75 m/sn'ye sınırlar, 8 m'yi aşınca veya engelde kopar; taşıma ve balonla aynı anda kullanılamaz. Çekilebilir yük tüm ayak izi taramasıyla iner, oturur ve geri yüklenir; mevcut konumundan aşağı süpürür (güverte ile çatı aynı collider'da olsa da güvertede durur). Örnek: çapa (−32, −69), gemi rotası üzerinde. |

Girdi: dokuz alet başlangıçta verilir; `R` / sağ çubuk tıklaması döngü, sol tık / RT kullanım, E / A etkileşim, sağ tık / LT sonar (değişmedi). Seçili alet sol tıkı kullanıyorsa kaynak istemi hasat kısayolunu göstermez.

Kayıt: şema 5 korunur; isteğe bağlı `cutBarriers` (kimlik, kısmi ilerleme, açık). Mıknatıs mevcut kurtarılmış eşya ve envanter kaydını, çekici mevcut eşya konumlarını kullanır. Doğrulama: bilinmeyen bariyer, sınır dışı ilerleme, kapalı/yarım ızgaranın arkasındaki ganimetin kurtarılmış veya kargoda görünmesi, yalnız envantere alınabilen sabit ganimet için kargo kaydı ve balon alamayan yük için yüzer kayıt reddedilir (yedek yüklenir).

Doğrulama: EditMode 327/327, PlayMode 202/202 (alet döngüsü klavye + gamepad, dedektör/tarayıcı, mıknatıs/kesici/çekici yeniden yükleme ve normal kayıt tetikleyicileri, engebeli zemin ve güverte altı çatıda çapa, sahte kayıtlar), `Builds/ATL-D03.0` build PASS. Dokuz aletin oyun kamerası görüntüleri `Builds/Reports/D03.0` altında (oyun sesi kapalı, her biri 5 kare; çekici 2,29 m sürükledi). Çekici probu, çapa oturmadan önce nişan alıp bağlanamıyordu; prob artık oturmayı bekleyip kamera ışınıyla 4 m içinde çapayı doğruluyor (Codex `debugger-447c06`; yalnız `EquipmentProbe.cs`). Performans (1080p, D02.1 ile dönüşümlü, iki geçiş): başlangıç 501–534 → 435–482 FPS, kumlu alan 445–461 → 411–442, batık 427–430 → 344–439; p99 2,9–3,8 → 3,3–5,6 ms; draw call batıkta 983 → 1009. D03.0 başlangıçta %4–13 daha yavaş (ikinci geçişte makine dalgalandı); 60 FPS hedefinin çok üstünde.

İnceleme (Codex `reviewer-715003`, 3 tur): tur 1 kritik 0, önemli 3 (çekicinin 2,8 m/sn'ye çıkması ve araziye girmesi, su altında kayıt deneyen testler, kapalı ızgara arkasındaki alınmış ganimeti kabul eden kayıt), küçük 3 — düzeltildi. Tur 2 kritik 0, önemli 1 (engebeli zeminde/çatı altında çapa), küçük 2 — düzeltildi. Tur 3 kritik 0, önemli 1 (güverteyle aynı collider'daki çatı altında çapanın güverteden geçmesi), küçük 1 (açık ızgarada sahte kargo kaydı) — düzeltildi; son yama üç tur sınırı nedeniyle reviewer'a gönderilmedi, Unity testleriyle doğrulandı.

Açık: kullanıcı denemesi (alet hissi, modeller); başlangıçtaki küçük FPS düşüşü; D03.1 satın alma dengesi; D02.1 ekonomik denge riski (§19).

## 21 | D03.0.1: ekipman eğitim alanı ve kullanılabilirlik (01.12.2026)
D03.0 kullanıcı tarafından kabul edilmedi: yalnız kürek denenebildi, aletler zor bulunuyor, nasıl kullanılacakları belirsiz ve zayıf hissettiriyordu. D03.0.1 yeni alet eklemez; mevcut dokuz aleti bulunur, anlaşılır ve güçlü yapar. Kullanıcı denemeden kabul sayılmaz.

**Eğitim alanı.** `Equipment_Playground` sahnesi (`EquipmentPlaygroundSceneBuilder`, dünya kimliği `world.equipment_playground`). Doğuş (0, −7, 0); dokuz istasyon Y = −8'de 10 m'lik halkada: kürek (0, 10), vakum (6,43, 7,66), su jeti (9,85, 1,74), matkap (8,66, −5), dedektör (3,42, −9,40), tarayıcı (−3,42, −9,40), mıknatıs (−8,66, −5), kesici (−9,85, 1,74), çekici (−6,43, 7,66). Her istasyonun tabelası alet, hedef, girdi ve görevi yazar; istasyon kendi başına sıfırlanır. Oksijen, para ve kapasite yalnız bu sahnede sınırsızdır. Kayıt dünyası gerçek kayıttan ayrıdır. İstasyonlar yalnız gerçek mekanikleri kullanır (kazı sitesi, gömülü nesne, kesilebilir bariyer, çekilebilir yük). Kilitli (eski ızgara düzenindeki) bölge sıfırlanmaz; oyuncuya açık uyarı gösterilir, tortu defteri bozulmaz.

**Kullanılabilirlik.** Ekipman çemberi: `Z` basılı tut (Q yoldaş komutunda dolu) veya D-pad aşağı + sağ çubuk; tıklama bir kez seçer, yeniden açmak için Z bırakılmalı. `R` döngüsü korunur. Çember açıkken alet girdisi askıya alınır; çekici halatı ve tarayıcı izleri korunur. HUD seçili aleti, amacını ve girdisini gösterir (`ExcavationHud`, `InventoryHud`). Hedefe nişan alınca bağlamsal ipucu, geçersiz kullanımda geri bildirim verilir. Coral Gardens'a rehber tabelalar eklendi; orada kaynaklar sınırsız değildir.

**Güç (önce → sonra).** Vakum, profil C: erişim 3 → 3,5 m, tık başına 2 → 10 mm; ilk saniye 317 → 1588 L/sn, 10 sn ortalaması 495 L/sn (20.000 L kapasite kesmesinin altında ölçüldü). Su jeti, arcade: erişim 3 → 3,4 m, tık 0,08 → 0,07 sn. Matkap, arcade: 2,6 → 2,9 m, 0,10 → 0,085 sn. Jet, matkap ve vakum erişimleri `arcade.reach` alanındadır; profil A/B değişmedi. Tarayıcı: 12 → 14 m, bekleme 3 → 2,5 sn, iz süresi 5 → 6 sn. Mıknatıs: 3,8 → 4,5 m, 5 → 6,5 m/sn. Kesici: 2,7 → 3,25 m. Çekici: 4 → 4,5 m. Dedektör pasif sinyal verir (aktif alet değilken de batı önbellek hedefini çözer); tarayıcı kimlik vermeden boyut/derinlik gösterir. İki aletin amacı tabelada ve HUD'da ayrılır. Mıknatıs ve çekici görünür fiziksel hareket gösterir.

**Kayıt.** Şema 5 korunur. Kurtarma nesneleri kaydedilirken `SaveManager` kendi sahnesindeki `SalvageWorld`'ü kullanır (sahneye bağlı arama). Böylece tekil nesne değişse bile başka sahnenin eşyası kayda karışmaz.

**Performans.** Aktif olmayan ekipman kare başı işi atlar; `PlayerInteractor` ışın tamponu yeniden kullanılır ve büyür. 1080p, oyun sesi kapalı, D03.0 ile dönüşümlü:

| Nokta | D03.0 FPS | D03.0.1 FPS |
|---|---|---|
| Başlangıç | 452–475 | 454–462 |
| Önbellek | 396–400 | 376–409 |
| Batık | 379–413 | 395–399 |

İkisinde de p99 3,4–4,5 ms. D03.0'ın başlangıçtaki %4–13 düşüşü ölçülebilir biçimde geri kazanılmadı. Fark gürültü içinde; 60 FPS hedefinin çok üstünde.

**Doğrulama.** EditMode 327/327, PlayMode 219/219. Dokuz istasyon gerçek girdiyle tamamlanır (ışınlanma veya prob manuel kanıt sayılmaz). İstasyon sıfırlama, iki istasyonda kazı sonrası bölge ve toplam defter, mıknatıs çanta farkı, çember ve izolasyon testleri geçer. `Builds/ATL-D03.0.1` build PASS. Oyun sesi kapalı eğitim alanı görüntüleri dokuz aletin hepsi için `Builds/Reports/D03.0.1` altındadır (45 kare). Gerçek kayıtlar değişmedi. Başlatıcılar: `Ekipman_Egitim_Testi.cmd`, `Okyanus_Testi.cmd` (ikisi de `TestKayit`).

**Ajanlar.** Codex `developer-26b321` (3 tur), `reviewer-2a2ad9` (2 tur).

**İnceleme.** Tur 1, kritik 0. Önemli 4 bulgu düzeltildi:
- Ek sahne yüklemesinde eğitim eşyası Coral kaydına sızıyordu.
- Kilitli istasyon sıfırlaması defteri bozuyordu.
- Çember çekiciyi koparıyordu.
- Jet ve matkap erişimi A/B'ye sızıyordu.

Küçük 3 bulgu da düzeltildi: çift seçim, sıfırlama testlerinin kapsamı ve `RaycastAll` ayırması. Tur 2, kritik 0, önemli 3; hepsi Coral ile eğitim alanının aynı anda ek sahne olarak yüklenmesiyle ilgili:
- Sahneler arası etkileşim ve terminal.
- Eğitim alanındaki dolum kontrol noktası.
- Sahne kapanınca ortak girdi varlığının kapanması.

Bu üç bulgu düzeltilmedi: gerçek oyun tek sahne yükler ve `-atlantisScene` ilk sahnenin köklerini kapatır. Açık risk olarak kayıtlıdır.

**Açık riskler:**
- Yukarıdaki ek sahne yükleme riskleri.
- Bir çıkış çökmesi: 0xC0000005, yaklaşık 15 koşuda 1; Graphics Jobs kapalı.
- Build problarında arada görülen odak/girdi zamanlaması hataları ("Could not equip slot N", "Could not swim to the approach"); tekrar denemede geçti.
- Başlangıç FPS farkı.
- D02.1 ekonomik denge (§19), D03.1 satın alma dengesi.

**Kullanıcı kabulü (01.12.2026): kısmi.** Kürek ve vakum kabul edildi. Diğer ekipmanların çoğu mevcut içerik için gereksiz bulundu. D03.1 başında (ed1603f) ana oyun seti kürek, vakum, metal dedektörü, el sonarı ve kaldırma balonuyla sınırlandı. Jet, matkap, tarayıcı, mıknatıs, kesici ve çekici silinmedi. Bunlar `Equipment_Playground` içinde test edilebilir kalıyor. Coral Gardens'ta hiçbir keşif bu aletleri zorunlu kılmıyor: ambar ızgarası açık başlıyor, ağır çapa taşıma ekipmanıyla alınıyor, hurda elle toplanıyor. Kayıtlı gizli alet seçimi küreğe düşüyor. Eski kayıt hakları ve `cutBarriers` korunuyor. Doğrulama: EditMode 327/327, PlayMode 220/220.

## 22 | D03.1: ilk oyun döngüsü ve görsel ekipman çarkı (02.12.2026)
Yeni kayıt teknede 0 parayla başlar. Kürek, metal dedektörü, el sonarı, kaldırma balonu ve el eleği ücretsizdir. Vakum terminalde 500'e satın alınır; şema 6 öncesi kayıtlar vakumu ve Derinlik Modülü haklarını korur. Değerler veri varlıklarındadır (geçici denge):

| Kalem | Başlangıç | Satın alma |
|---|---|---|
| Vakum | kilitli | 500 |
| Tortu taşıma | 600 L | 550 → 1.200 L; 1.150 → 2.400 L |
| Tekne deposu | 4.800 L | — |
| İşleme | el eleği 25 L/sn | oluk 150 → 200 L/sn |
| Oksijen | 120 sn | 350 → 160 sn; 950 → 220 sn |
| Güvenli derinlik | 30 m | 450 → 50 m; 1.000 → 80 m |
| Çanta / palet / taşıma | 12 yuva / ×1 / 50 kg | 180 → 24; 250 → ×1,25; 250/650 → 100/200 kg |
| Balon / sonar / dedektör | 150 kg / 40 m / 8 m | 450/1.200 → 500/1.000 kg; 300/900 → 100/200 m; 200 → 16 m |

Mineraller bakır/gümüş/altın/yakut/eski sikke 4/8/20/40/60 (≈0,62 para/L). Teknenin yanında iki yenilenen küçük ganimet noktası, kayıtlı seed ve nesil ile kontrollü rastgele tür seçer (90 sn, 25 m erteleme). Satış ve kaynak silme aynı anlık görüntüde; terminal sahne eşitliğini denetler; satır satışı da sahip olunmayan tariflerin sınırlı malzemelerini ayırır. Limit aşan eski tortu silinmez, boşaltılabilir.

Ekipman çarkı (Z basılı / D-pad aşağı, R döngüsü korunur): koyu perde, halka üzerinde low-poly alet ikonları (`EquipmentIconBaker`, `Assets/Atlantis/Content/UI/Icons`), teal vurgu, merkezde ad, işlev, tuş ve hedef; kilitli vakum "Terminal: 500" gösterir ve seçilmez. Fare yön çizgisi, tık veya Z bırakma ile seçim, merkez ölü bölge; odak kaybında iptal. HUD köşesinde build etiketi (`Application.version`, görev + commit). `-atlantisWheelProbe <yuva>` yalnız izole, salt okunur capture içindir.

**Doğrulama.** EditMode 347/347, PlayMode 227/227 (a7d7d91), temiz build PASS, bağımsız reviewer (`reviewer-114526`): kritik/yüksek 0, 5 orta/düşük bulgu düzeltildi. Çark görüntüleri `Builds/Reports/D03.1`. Ajanlar: developer-8f43df, researcher-e97f65, developer-307dea. İlk gelir süresi ölçülmedi; hesapla ≈2,5–3 dk, vakum ≈5–6 dk.

**Kullanıcı kabulü (02.12.2026).** Kullanıcı `Builds/ATL-D03.1` build'ini test etti ve beğendi (ayrıntılı manuel sonuç verilmedi). İlk deneme eski D03.0.1 başlatıcısıyla yapılmıştı; build etiketi bu karışıklığı önlemek için eklendi.

Açık: kürek ve dedektörün oyun içi modellerinde parça boşluğu (yalnız ikonda düzeltildi); tam PlayMode koşusunda bir kez görülen yüzme hedefi zamanlama flakiness'i (tek başına ve sınıfla geçti); Editor Play gerçek kaydı yazar, görüntüler yalnız izole build'den alınır.

## 23 | D04: büyük kurtarma operasyonları (02.12.2026)
Mevcut kazı, taşıma, kaldırma balonu, teslim ve satış sistemleri genişletildi; karmaşık fizik yok. Bir yük `SalvageDefinition` içinde kaldırma bağlantı noktaları (socket) tanımlayabilir. Her balon bir noktayı doldurur, kapasiteler toplanır; yük ancak bütün noktalar dolu ve toplam ≥ ağırlık olduğunda yükselir. Yetersiz son bağlantı balon harcanmadan reddedilir ("Kapasite yetersiz: 300/400 kg"). Kısmen bağlı yük zeminde kalır ve bağlantılar kalıcıdır. Noktası olmayan yükler eski tek balon yolunu kullanır (ticari batıktaki heykel). Operasyon yükleri önce kazıyla açığa çıkarılmalıdır (`BuriedExcavationObject` açığa çıkma kapısı); takılan yük ulaşılabilir kurtarma noktasına döner. Bırakılan/yüklenen taşıma yükleri zemine gömülmez.

| Operasyon | Yük (kg / değer) | Bağlantı | Kazı yaması |
|---|---|---|---|
| A · Gemi topu (3,63 m namlu, tekerlekli kızak, yarı gömülü) | 140 / 500 | 1 (ücretsiz balon yeter) | 8 × 8 m |
| B · Antik heykel | 400 / 1.100 | 2 (Kademe II balon gerekir) | 12 × 12 m |
| C · Batık kargosu | gemi parçası 120 / 380; sandık 480 / 900; bronz çan 800 / 1.600 | 1 / 2 / 2 | 12 × 16 m |
| D · Gömülü antik oda | altın maske ve mücevherli idol, 30 / 350 | elle taşıma | 8 × 8 m |

D'de kumla kapalı giriş, giriş izinin tamamı kazılınca açılır (kürek normal nişanla yeter); oda kaldırılmaz. Her operasyonda sonar POI'si, bayraklı yüzey şamandırası ve yanan bağlantı halkaları vardır. Toplam kazı yaması 45 parça (16'sı batı gömüsü). Kayıt şeması 7: yük başına isteğe bağlı `(socketId, capacityKg)` ve açılmış giriş kimliği; şema 6'daki teslim/satış/yüzen/taşınmış durumlar korunur, tamamlanan operasyon yeniden ödeme vermez. Değerler geçici denge değerleridir.

**Doğrulama.** EditMode 366/366; PlayMode 234 test, tam koşuda 233 geçti, tek başarısız test (yeni `DownwardCarryDropAndOldBuriedPoseRecoverAboveOrdinaryTerrain`) ön koşulu gerçek çarpışmada oluşmadığı için gömülü pozu kayıt üzerinden verecek şekilde düzeltildi ve tek başına geçti. Temiz build PASS (`Builds/ATL-D04`, 40754ae). Bağımsız reviewer `reviewer-16dffe`: çift ödül/kilitlenme/kayıt bulgusu yok; 1 P2 (kalıntı zemine gömülebilir) ve 1 P3 (giriş kürekle açılmıyor) düzeltildi. Kazı öncesi görüntüler `Builds/Reports/D04` (sessiz, izole kayıt). Ajanlar: researcher-4625a9, developer-658faa (3 tur), reviewer-16dffe.

| Nokta (1600×900, kazı öncesi) | Ort. FPS | %1 düşük | Draw call | p99 ms |
|---|---|---|---|---|
| A Top | 597 | 320 | 754 | 2,65 |
| B Heykel | 592 | 347 | 896 | 2,56 |
| C Batık | 553 | 303 | 1.596 | 3,01 |
| D Oda | 578 | 337 | 170 | 2,87 |
| Başlangıç | 630 | 341 | 100 | 2,74 |

Açık: dört operasyon gerçek oyuncu girdisiyle yalnız PlayMode testlerinde tamamlandı (gerçek build içinde manuel oynanış ve kazı sonrası görüntüler kullanıcı testine kaldı); büyük kazı sırasında sürekli vakum performansı ölçülmedi; C bölgesinde draw call 1.596; kullanıcı isteğiyle top 1,35× büyütüldü ve kızağı kumdan görünecek şekilde gömüldü (a84d0cc; EditMode 366/366, PlayMode 234/234). Bu build'de tekrarlanan ölçümler oynak: A/B/C 360–400 ort. FPS, D/başlangıç 520–535, p99 ≤ 4,5 ms; değişmeyen noktalar da düştüğü için fark makine yüküne bağlandı, kesin performans karşılaştırması değildir. **Kullanıcı kabulü (02.12.2026):** dört operasyona ayrı ayrı 4/5 verildi; diğer kriterler puanlanmadı. Kapanışta reviewer-ffddef (delta 094b659..a84d0cc) gameplay hatası bulmadı; tek P3 (gömülü bırakma testinin ön koşulu) düzeltildi.

## 24 | D05: büyük kazı alanı (02.12.2026)
Yeni yön (GDD §00): ana mekanik kum kazma ve makineler. Coral Gardens'a mevcut içeriğe dokunmadan `excavation.coral_gardens.large_dig` eklendi: X −108…−44, Z −25…39 (64×64 m), profil C (4 m chunk, 125 mm aralık, pürüzsüz kum, mevcut kürek ve vakum), taban 4 m, ~8 m giriş rampası, kelp koridoru ve kayalık ayakları korumalı. 256 chunk; tüm okyanus mesh'e çevrilmedi. Builder `Build(false, 16|32|64)` ve menü varyantları ölçek karşılaştırması içindir; her ölçeğin kendi ızgara sürümü vardır (kayıtlar ölçekler arasında taşınmaz).

**Performans tasarımı.** Yalnız değişen chunk'lar kirlenir; collider pişirme kare bütçeli (4) ve render hazırlığı 1,5 ms yumuşak bütçeyle karelere yayılır, grup atomik değişir (dikiş/boşluk yok). Kurtarma yenilemesi değişen ayak izine sınırlıdır. Yüklemede kayıtlı farklar ilk pişirmeden önce uygulanır, ikinci tam geçiş yok. Kayıt yalnız değişen chunk'ları yazar (şema 7 aynı). Kazı yolunda kare başına GC 0. Geniş kesimlerde kenar yumuşatma ve eğim sınırı dik duvar "tarak" görüntüsünü kaldırır. Kürek ve vakum bu alanda 4 m tabana iner; diğer alanlarda vakum 550 mm kalır. Bu alanda 600 L tortu dolunca kazı durmaz; fazla kum değersiz olarak atılır (taşınan + atılan = kazılan, tam muhasebe). Buluntular: 0,2–0,6 m başlangıç geliri (sikke, küçük sandık), 1–2 m cepler, ~3,3 m'de iki balonlu derin hazine; alana özel eleme dağılımı; sonar POI ve şamandıra.

**Ölçek karşılaştırması** (1600×900, 30 sn sürekli kazı, izole kayıt; ilk tur 29cdbe5, 64 m son ölçüm 42d6f49):

| Ölçek / prob | Ort. FPS | %1 düşük | p99 ms | Collider ort./maks. ms | Kayıt anlık görüntüsü | Soğuk yükleme | Yönetilen bellek |
|---|---|---|---|---|---|---|---|
| 16 sweep / wide | 616 / 641 | 268 / 288 | 3,4 / 3,0 | 0,45 / 1,07 · 0,48 / 1,03 | 0,37 / 0,08 MB | 0,58–0,59 s | 16 MB |
| 32 sweep / wide | 647 / 603 | 278 / 228 | 3,3 / 4,0 | 0,46 / 1,04 · 0,54 / 1,19 | 0,81 / 0,47 MB | 0,63–0,65 s | 24 MB |
| 64 sweep / wide (ilk) | 449 / 391 | 90 / 93 | 7,7 / 7,7 | 0,67 / 7,72 · 0,73 / 6,22 | 1,98 / 2,55 MB | 0,80–0,83 s | 54 MB |
| 64 sweep / wide (son) | 314 / 302 | 169 / 148 | 5,5 / 6,0 | 0,65 / 1,44 · 0,75 / 1,67 | 1,98 / 2,61 MB | 0,87–0,94 s | 49–53 MB |

Son 64 m'de yayın karesi en fazla 3,7 / 4,1 ms, atomik değişim ≤ 0,36 ms; kare başına GC 0. Karelere yayma en kötü kareyi ve %1 düşüğü belirgin iyileştirdi; ortalama FPS düştü (ölçüm aynı makinede farklı saatte, önceki oturumlarda da ±%30 oynama görüldü; kesin neden ayrıştırılmadı). 60 FPS hedefi her ölçekte büyük payla korunur. CPU/GPU ms "n/a" (development build alınmadı).

**Doğrulama.** EditMode 374/374, PlayMode 238/238 (42d6f49). Windows build PASS, izole smoke iki açılış 0 hata, gerçek kayıt değişmedi. Bağımsız reviewer: reviewer-2cce9a (P2 vakum derinliği, P3 iki kareye yığılma; düzeltildi); son fark incelemesi reviewer-4e8865 çalışma zamanı hatası bulmadı, tek P3 (hazine testi 2,7 m kesimin yayınını beklemiyordu) düzeltildi ve test geçti. Oyun kamerası görüntüleri `Builds/Reports/D05`. Ajanlar: researcher-558231, developer-1a5fc8 (3 tur), reviewer-2cce9a, reviewer-4e8865. D04 kapanış incelemesi reviewer-ffddef. Kalıcılık ve kayıt geri yükleme, chunk sınırı ve 4 m derinlik PlayMode testleriyle (`LargeDigWideBrushCrossesChunkSeamsToFourMetresAndDiverCanExit`, `LargeDigSaveRestoresPublishedGeometryAndKeepsStarterCoinCollected`, `EquippedVacuumUncoversLargeDigHoardAndKeepsBalloonAttachmentOnReload`) doğrulandı.

**Sınırlı kaynak riski ve öneri.** 64×64×4 m ≈ 16.384 m³; buluntular sonlu. Kum değersiz olduğundan kilitlenmeyi önleyen şey gelirdir: (1) zorunlu ilerleme yalnız garantili ve geri alınabilir buluntulara bağlanmamalı; (2) sonraki makine için tükenmeyen bir taban gelir korunmalı (yenilenen küçük ganimet noktaları ve eleme mineralleri, D03.1); (3) ileride yeni kazı alanları ilerledikçe açılmalı (GDD §00), böylece bir çukur tükendiğinde sonraki alan açılır; (4) "boş çukur + sıfır para + kilitli makine" senaryosu her yeni ekonomi adımında test edilmeli. D05'te zorunlu bir kilit eklenmedi.

Açık: büyük makine fırçaları için tek PhysX pişirmesi yumuşak bütçeyi aşabilir; geniş kazıda ek native mesh belleği; bu alanda yüzeyin yerleşme animasyonu oynamıyor (yayında değişiyor); dolu kayıtla soğuk yükleme ölçülmedi; gerçek oyuncu girdisiyle uzun süreli manuel kazı kullanıcı testine kaldı. **Kullanıcı kabulü (03.12.2026):** alan büyüklüğü, derin kazı, pürüzsüzlük, görsel tatmin ve performansın beşine de 4/5; D05 kabul edildi. Performans riskleri (64 m ortalama FPS düşüşünün nedeni, development build ölçümü, dolu kayıtla yükleme, büyük fırçada tek PhysX pişirmesi) açık kalır.

## 25 | D06.0: biyolojik kazı aletleri — Kazıcı Yengeç ve Emici Salyangoz (03.12.2026)
GDD §00.1 (v2.1 biyolojik kazı) ve GorselStil.md'deki yeni sanat yönüyle ilk iki küçük canlı. Kazı kodu yeniden yazılmadı: `ExcavationToolKind.Shovel` = **Kazıcı Yengeç**, `Vacuum` = **Emici Salyangoz**; araç kimlikleri, kayıt alanları, açılmış haklar, 500'lük satın alma, kazı hızı ve kapasite muhasebesi aynıdır. Diğer aletler ve eski metal modeller silinmedi.

**Varlık hattı.** Blender 5.3 (Steam) ile deterministik Python betikleri: `Art/Creatures/Source/build_crab.py`, `build_snail.py`, `creature_pipeline.py`; `.blend` kaynakları (göreli yollar), 2K doku kaynakları, `Art/Creatures/Renders` inceleme görüntüleri, `Art/Creatures/README.md` (komutlar, klip aralıkları). Unity çıktıları `Assets/Atlantis/Content/Creatures/{Crab,Snail}`; **Atlantis → Setup Creature Tools** (idempotent) içe aktarma ayarlarını, URP Lit malzemeleri, animator controller ve `Tool_Crab` / `Tool_Snail` prefab'larını kurar. İkonlar **Bake Equipment Icons** ile gerçek modellerden üretilir.

| Canlı | Üçgen | Kemik | Malzeme / doku | Klipler |
|---|---|---|---|---|
| Kazıcı Yengeç | 14.704 | 30 | 1 · 2K renk/normal/pürüzlülük | Idle, DigStrike (temas k.12), DigHold (temas k.9), Equip |
| Emici Salyangoz | 14.976 | 23 | 1 · 2K renk/normal/pürüzlülük | Idle, SuckStart, SuckLoop, SuckStop, Equip |

**Davranış.** Yengecin temas karesi kürek ısırmasına (aralığın %40'ı) bağlıdır; tek basış DigStrike, basılı tutma DigHold. Salyangoz başla/döngü/dur; erken bırakmada ağız bulunduğu pozdan kapanır; kazılan taneler ağza akar. Organik emiş ve kıskaç sesleri `ProceduralAudio` ile üretilir. Alet değişimi, çark, menü ve ölüm animasyonu iptal eder. Taşırken boşta canlılar gizlenir, etkin kazıda görünür (D06.0 öncesi kural). Birinci şahısta iki canlı da 3/4 açıyla tutulur (yüz, gözler, kıskaç/ağız görünür), su altı sisine karşı yalnız canlı katmanına gölgesiz dolgu ışığı vardır; iki rig sahne açılışında önceden değerlendirilir. Mağaza, HUD, çark, ipuçları ve eğitim alanı yeni adları kullanır.

**Doğrulama.** EditMode 376/376. PlayMode 243 testte tam koşu 242/243: `EquippedVacuumUncoversLargeDigHoardAndKeepsBalloonAttachmentOnReload` yalnız tam koşuda bir kez düştü (kazı derinliği 0,17 m'de kaldı), tek başına ve sınıfıyla (40/40) geçti; tam koşuya özgü girdi zamanlaması dalgalanması olarak açık risk. Windows build PASS (`Builds/ATL-D06.0`, 1b8af3f), izole smoke iki açılış 0 hata, gerçek kayıt değişmedi. 64 m alanda performans (b9500b6): sweep 388 FPS ort., %1 düşük 147, p99 4,8 ms; wide 395 / 190 / 4,8 ms; GC/kare 0 — D05'e göre gerileme yok. Alet probu: yengeç 442 FPS / p99 3,3 ms, salyangoz 425 FPS / p99 3,6 ms; ilk kuşanma karesi ~2–3 ms. Görüntüler `Builds/Reports/D06.0` (oyun kamerası, sessiz, izole kayıt) ve `Builds/Reports/D06.0/Blender`. Bağımsız reviewer `reviewer-69cd1c`: 1 P2 (taşırken görünmez kazı) ve 4 P3 (erken bırakma sıçraması, son tik taneleri, kabuk şeridi, mutlak Blender yolu) düzeltildi. Ajanlar: developer-9b10cd (Blender, 3 tur), developer-2bad10 (Unity, 4 tur), reviewer-69cd1c.

Açık: salyangozun ağzına akan kum akışı küçük ve az belirgin; birinci şahıs renkleri sis içinde hâlâ biraz koyu; salyangoz göz kapakları yandan hafif köşeli; derin hazine testi tam koşuda zamanlama dalgalanması; "ticari kalite" iddiası kullanıcı görsel onayına bağlıdır. Büyüme, komut, binme ve otomasyon D06.1+. Kullanıcı kabulü bekleniyor.

## 26 | D06.0.1: Atlantisli karakterler, birinci şahıs gövde ve elde tutulan canlılar (04.12.2026)
GDD §00.2 ve `docs/Project_Atlantis_Art_Bible.md`. D06.0 kullanıcı puanı 61/70 (model/stil 5/5, birinci şahıs tutuş 1/5); bu görev tutuşu düzeltir. Kazı gücü, hızlar, ekonomi, araç kimlikleri, oksijen/basınç mekaniği değişmedi.

**Varlıklar.** Blender 5.3 deterministik betikler `Art/Characters/Source` (renderlar `Art/Characters/Renders`, ön/yan/arka/3/4 + konsept karşılaştırma). `Atlantean_Male.fbx` 37.640 üçgen, `Atlantean_Female.fbx` 38.368 üçgen; ortak 85 kemikli Humanoid rig, göz yüksekliği 1,055 m; yüz blendshape'leri (göz kırpma, Joy, Surprise, AngryPuff, StarEyes, A, smile, frown); soketler (küpe, kolye, bilezik, baş, saç süsü, kemer, el tutma). Ortak `Atlantean_Animations.fbx`: Idle, Walk, Swim, SwimIdle, HoldCrab, DigCrab (temas k.13 = %40), HoldSnail, SuckSnail, Equip, Carry, Wave. Yengeç kıskaçları büyütüldü (~1,6× / 1,3×); iki canlıya `Grip_L`, `Grip_R`, `ClawTip` / `MouthTip` soketleri eklendi.

**Unity.** **Atlantis → Setup Atlantean Characters** (idempotent): Humanoid avatar, `AtlanteanLit` (renk tonları + biyolüminesans), `OxygenBubble` (şeffaf, fresnel/iridesan), animator (hareket katmanı + kol katmanı), `Character_Atlantean_Male/Female` prefab'ları. `AtlanteanPlayerVisual` hareket durumunu (yürüme/yüzme) ve kol pozunu (0,18 s geçiş) sürer; gövde kapsül tabanına oturur. Birinci şahıs kamera `AtlanteanHead` katmanını çizmez (baş, saç, kulak, boyun, baloncuk); ikinci tam sahne çizimi yoktur, gözlemci için gövde tamdır (co-op hazırlığı, `Wave` hata ayıklama ile oynatılabilir). Baloncuk göz derinliğine göre yalnız su altında görünür. Seçim: `-atlantisCharacter male|female`, varsayılan erkek.

**Tutuş ve hedef.** `AtlanteanCharacter.Hold` iki kemikli el IK'sı ile elleri `Grip_L/Grip_R`'ye götürür; canlı ellerin arasında taşınır. Yengeç: ısırma anında `ClawTip` kazının gerçek temas noktasına uzanır (erişim dışında sağa kayma erir), toz bulutu temas noktasında doğar. Salyangoz: `MouthTip` kazı hedefine bakar; dik bakışta ağız gövde/kol arkasında kalmasın diye tutuş yatay yön + dünya yukarısı boyunca itilir. Görsel hedef ile kazı kodunun hedefi aynı noktadır.

**Testler.** Karakter prefab/avatar/soket/klip, FP kamera maskesi, el-tutma toleransı, `ClawTip` temas, `MouthTip` yönü, baloncuk yüzey/su altı, `-atlantisCharacter female`, örtüşme (bakılan noktadan pişmiş mesh'e ışın) testleri. Kararsız derin hazine/yüzme testlerinin kök nedeni: sentetik giriş cihazları `PlayModeInputSettings.AddDevice` ile kaydedilmediği için editör odak değişiminde basılı tutma kayboluyordu; düzeltildi (debugger-9a1b2e).

**Doğrulama (eec5480).** EditMode 381/381, PlayMode 250/250, Equipment Playground sınıfı 30/30. Windows build PASS (`Builds/ATL-D06.0.1`, etiket `ATL-D06.0.1 · eec5480`, `Karakter_Testi.cmd [female]`). İzole smoke iki karakter 0 hata, gerçek kayıt değişmedi. 64 m: sweep 433 FPS ort., %1 düşük 228, p99 3,95 ms; wide 412 / 210 / 4,41 ms; GC/kare 0 (pencere simge durumunda ölçüldü, D06.0 ölçümleriyle birebir kıyas değil). Alet probu: yengeç 525 FPS / p99 4,0 ms. Görüntüler `Builds/Reports/D06.0.1` (oyun kamerası, izole kayıt) ve `Builds/Reports/D06.0.1/Blender`. Reviewer `reviewer-d94b4f`: P1 salyangoz, P2 uzak ısırma/geçiş/baloncuk/havada ayak, P3 Humanoid düzeltildi; son ince ayar farkı yeniden incelenmedi. Ajanlar: developer-74d115, developer-9b10cd, debugger-9a1b2e, developer-878866, developer-64f005, developer-4147c3, reviewer-d94b4f.

Açık riskler: salyangoz 45° bakışta kol erişimi nedeniyle ağız hedefin altında görünür (ekran yükseklik farkı ~0,27; testte eşik 0,30, düz bakış kontrolü önde kum olmadığı için 45°'ye çevrildi); salyangoz kabuğu karede baskın; `WheelKeepsScannerContactsUntilToolSwitch` sınıf koşusunda bir kez düştü; build vakum probu 5 koşunun 1'inde kazı yapmadan bitti. Kullanıcı kabulü bekleniyor; D06.1 başlamadı.

## 27 | D06.1: canlı gelişimi — Kazıcı Yengeç ve Emici Salyangoz (06.12.2026)
GDD §00.1 (D06.1 notu), Art Bible §5. Ön kapanış: karakter modellemesi son geliştirme aşamasına ertelendi; reddedilen v2/v3 kafalar `Art/Characters/Archive/D06.0.1b_v2_rejected`, `D06.0.1c_v3_rejected` altına taşındı, oyundaki gövde geçici yer tutucudur; el/tutuş/gövde altyapısı korunur. Model üretim aracı indirilmedi.

**Veri.** `CreatureGrowthDefinition` (Player/Runtime): kimlik (`creature.crab`, `creature.snail`), tür (`ExcavationToolKind`), isteğe bağlı sahiplik (`upgrade.vacuum` ≥ 2), seviye başına ad, fiyat, `power`, `width`, `speed`, `size`, prefab ve ikon. Varlıklar `Content/Data/Creatures/Growth_{Crab,Snail}.asset`, **Atlantis → Setup Creature Growth** ile üretilir ve `GameContent.creatureGrowth` dizisine bağlanır. Seviye 1 değerleri 1/1/1/1'dir, D06.0 davranışı birebir korunur.

**Uygulama.** Kazı kodu yeniden yazılmadı: `ExcavationTool` her (tür, seviye) için mevcut `ExcavationToolDefinition`'ın çalışma zamanı kopyasını üretir (`CopyForGrowth`): genişlik → yarıçap ve arcade yarıçapı/yumuşak kenar; güç → darbe başına derinlik ve gram; hız → yengeç aralığı (salyangozun 0,05 sn tiki sabit, hız tik başına gramla verilir). Kopyalar ekonomi değişiminde ve kayıt yüklemesinde yeniden uygulanır, sahibiyle yok edilir; seçili yuva korunur, başlamış yengeç darbesi eski tanım ve eski modelle biter. `size` yalnız etiket/istatistiktir; kalıcı boy FBX geometrisinden gelir (çift ölçek yok).

| Canlı | Seviye | Fiyat | Güç × | Genişlik × | Hız × | Boy × | Üçgen |
|---|---|---:|---:|---:|---:|---:|---:|
| Kazıcı Yengeç | 1 / 2 / 3 | başlangıç / 2000 / 3000 | 1 / 1,35 / 1,75 | 1 / 1,20 / 1,40 | 1 / 1,20 / 1,40 | 1 / 1,15 / 1,30 | 14.704 / 17.368 / 20.032 |
| Emici Salyangoz | 1 / 2 / 3 | 500 sahiplik / 1500 / 2500 | 1 / 1,30 / 1,60 | 1 / 1,20 / 1,45 | 1 / 1,25 / 1,50 | 1 / 1,15 / 1,30 | 14.976 / 18.612 / 21.436 |

**Ölçülen kazı kapasitesi** (build, `-atlantisDigProbe progress`, profil C, izole kayıt; yengeç 10 sn, salyangoz ilk 1 sn — salyangoz 600 L tortu sınırına 1 sn içinde ulaşır):

| Seviye | Yengeç L/sn (10 sn) | Yengeç alan > 2 cm | Salyangoz alan > 2 cm (1 sn) | Salyangoz maks. derinlik |
|---|---:|---:|---:|---:|
| 1 | 26,3 | 0,456 m² | 8,59 m² | 7,6 cm |
| 2 | 41,3 | 0,696 m² | 11,86 m² | 5,3 cm |
| 3 | ≥ 60 (600 L sınırı 10 sn'de doldu) | 0,867 m² | 16,32 m² | 3,6 cm |

**Ekonomi.** Yalnız para; açlık, XP, besleme, bekleme ve bakım yok. Fiyatlar reviewer tahminiyle (taze kumda L1 yengeç darbesi ≈ 17 para) birkaç toplama turu hedefler; oynanış testine göre ayarlanır. Testler: sentetik bütçe (haritadaki sonlu gelir tüm mağaza maliyetini karşılar), gerçek kazanç döngüsü (başlangıç yengeci kazar → teslim → işleme → toplama → satış → Sv2 alımı) ve tükenmiş kum sonrası yenilenen ganimetin satılabilmesi (ekonomik kilit yok).

**Mağaza, HUD, çark.** Ekipman Mağazası'nda "Canlılar" bölümü: sahiplik, "Seviye n/3", mevcut ve sonraki seviye değerleri (güç, gerçek kazı genişliği, hız, boy), fiyat, mevcut → sonraki seviye ikonu, "Satın al" / "Geliştir" / "Yetersiz para" / "En yüksek seviye". Genel listede `upgrade.vacuum` ikinci kez görünmez. Çark ve HUD "· Sv n" ve seviye ikonunu gösterir; uzun adlar tek satırda kalır.

**Görsel.** Blender `build_crab.py` / `build_snail.py --level 1|2|3` (L1 byte değil içerik eşdeğer doğrulandı), aynı kemik, klip ve soket adları; soketler büyüyen anatomiye taşındı. **Setup Creature Tools** seviye prefab'larını (`Tool_Crab_L2/L3`, `Tool_Snail_L2/L3`), **Bake Equipment Icons** aynı kadrajla seviye ikonlarını üretir. Satın almada 0,72 sn büyüme geçişi, canlı renklerinde parıltı halkası, ortak oyun sesi kaynağından çan; canlı elde değilse ilk görünüşte bir kez oynar. Salyangoz dik tutuşu sabitlerle ayarlandı (seri alanlar prefab import artefaktında eski varsayılanı tuttuğu için `const`): büyük hunide ileri/yan açıklık, ağız ekran yüksekliği sınırı, huni kamera–kum düzleminde kuma döner.

**Kayıt.** Seviyeler mevcut `EconomySaveData.upgrades` alanında; doğrulayıcı bilinmeyen kimlik ve > 3 seviyeyi, `upgrade.vacuum` < 2 iken salyangoz Sv2–3'ü reddeder. Canlı kimliği olmayan eski kayıt: yengeç Sv1, salyangoz sahipliği korunur. D06.0.1 build'inin şema 7 izole kaydı D06.1 build'inde `LoadedMain`, 0 hata. Testler yalnız geçici kayıt kökleri kullanır.

**Gerçek gelir (build, `-atlantisSedimentProbe 3000 1 -atlantisGrowthLevel n`, izole kayıt):** yengeçle 3000 L kaz → tekneye boşalt → el eleği 600 L + yıkama oluğu 2400 L → sat. Bir döngü brüt 1860 para (eleme satışı + oluk satışı; mineral çıktısı tohuma göre değişir, yolculuk ölçüme dahil değil).

| Yengeç seviyesi | Kazı süresi (3000 L) | Döngü süresi | Para / dk | Sonraki seviye fiyatı = aktif gelir süresi |
|---|---:|---:|---:|---|
| 1 | 79,3 sn | 115,3 sn | 968 | Sv2 2000 ≈ 2,1 dk |
| 2 | 36,1 sn | 72,1 sn | 1549 | Sv3 3000 ≈ 1,9 dk |
| 3 | 16,6 sn | 52,6 sn | 2121 | — |

İlk fiyatlar (600/1500, 1300/3000) ölçümle yarım–bir döngüde alınıyordu; 3da023e'de önceki seviyenin ≈ 2 dk aktif gelirine çekildi: yengeç 2000/3000, salyangoz önce 3000/5000 idi; salyangoz döngüsü ölçülünce (`-atlantisSedimentTool vacuum`) 1500/2500'e indirildi (6780787). Toplam canlı maliyeti o fiyatlarla 13.500 idi; sentetik bütçe testi 48.000 L sığ örnekle karşılıyor, gerçek döngü testi 2000'lik Sv2'yi gerçek kazı-işleme-satışla alıyor. Oynanış hissi kullanıcı testine bağlı.

**Salyangoz geliri (build, `-atlantisSedimentProbe 3000 1 -atlantisSedimentTool vacuum -atlantisGrowthLevel n`):** 3000 L kazı Sv1 1,96 sn, Sv2 0,96 sn, Sv3 0,47 sn; döngü 36,5–38 sn (tekne işlemesi baskın); gelir Sv1 2939, Sv2 3019 (5 ardışık koşu, sapma < 1), Sv3 3060 para/dk. Sv2 1500 ≈ 31 sn, Sv3 2500 ≈ 50 sn salyangoz geliri; seviye başına gelir artışı %2,7 / %1,4, bu yüzden salyangoz seviyeleri alan/konfor yükseltmesi olarak ucuz tutuldu. Toplam canlı maliyeti 9.500 (tüm ekipman 9.330).

**Oyun içi büyüme sesi (build, `-atlantisEquipmentProbe shovel -atlantisGrowthAudioProbe 2|3`, Unity dinleyici karışımı, Windows oturumu sessizken):** satın almadan 0 ms sonra başlar, tepe 0,122, RMS 0,019, 510 ms gürültü üstü, çan dalga biçimiyle korelasyon 0,994–1,000 (başka sesle ya da satın almadan önce başlamış çanla geçmez; negatif kontrol testleri). Kayıt `Builds/Reports/D06.1/Buyume_Sesi_OyunIci_Sv3.wav`, kaynak dalga `Buyume_Sesi.wav`.

**64 m kazı alanı, son build 18aac49 (1600×900, 30 sn, GC/kare 0, 50 ms üstü kare yok/1):** sweep 421 FPS ort., %1 düşük 236, p99 3,78 ms (yeniden yapım maks. 0,44 ms); wide 527 / 231 / 3,94 ms (1778 chunk yayını, kare başına ≤ 4 collider); seviye uygulanmış progress Sv1 381 / 215 / 3,94 ms, Sv3 357 / 184 / 4,32 ms. D05 ve D06.0.1 ölçümlerine göre gerileme yok.

**Doğrulama (18aac49).** EditMode 402/402. PlayMode 320/320: batchmode 315/320, kalan 5 `Cursor.lockState` testi simge durumundaki pencereli Editor'de 5/5. Salyangoz 45°/67° üç seviyede geçiyor; büyük kabuk dudak görüşünü kapatmasın diye sığ emişte huni ekseni dönüşü ve seviyeyle ölçekli kabuk eğimi; kamera sınırı tutmazsa huni kuma öncelik verir. Uzun karede yengeç ısırması kendi seviyesinin modeliyle çizilir. Büyüme sesi: 0,72 sn, tepe 0,29, RMS 0,066, ilk/son 5 ms 0,016/0,002 (25 ms yumuşak başlangıç; dalga biçimi testi; satın almada ortak kazı hoparlöründen bir kez), dinlemek için `Builds/Reports/D06.1/Buyume_Sesi.wav` (**Atlantis → Export Growth Chime**). Windows build PASS (`Builds/ATL-D06.1`, etiket `ATL-D06.1 · d7aa37f` (kod 18aac49 ile aynı; arada denenip geri alınan fiyat indirimi var), `Canli_Gelisim_Testi.cmd`). İzole smoke: taze açılış `Missing`, D06.0.1 şema-7 kaydı `LoadedMain`, Sv1–3 yengeç/salyangoz probu düz ve 45° bakışta başarılı, geçersiz/tek başına büyüme bayrağı ve bozuk tortu probu kayıt yazmadan reddedilir, 0 istisna; gerçek kayıt klasörü değişmedi. Performans (1600×900, seviye uygulanmış, 64 m alan, 30 sn): L1 400 FPS ort., %1 düşük 207, p99 4,05 ms; L3 406 / 184 / 4,00 ms; GC/kare 0; 64 m sweep (L1) 378 / 231 / 4,01 ms; alet probu Sv1–3 ~580–620 FPS, p99 ≤ 2,9 ms. Görüntüler `Builds/Reports/D06.1`: 11–13 / 21–23 düz bakış, 31–33 salyangoz ve 41–43 yengeç 45° etkin kazı, 01 çark, ikonlar, `Blender/`. İnceleme turları: reviewer-53108c, reviewer-f5a0ba, reviewer-6090a9, reviewer-5dd337 (her biri FAIL, bulgular düzeltildi; P1 hiç yok), reviewer-5f5a25 (P3 test kapsamı, düzeltildi), reviewer-5069aa (fiyat, PASS), reviewer-abf8cf (prob güvenilirliği, düzeltildi), reviewer-098f98 (P3 ses eşleştirici öncesi çan; 18aac49 düzeltti), reviewer-ecc558 son fark. Ajanlar: developer-68e77e, developer-53ac96 (Blender), developer-863457, debugger-e01d49, developer-9a6d59 (doğrulama araçları).

Yeni prob bayrakları (yalnız taze, izole, salt okunur oturum): `-atlantisGrowthLevel 1|2|3` (equipment ve tortu probu), `-atlantisProbePitch 10–89` (Coral Gardens kürek/vakum; `-atlantisStartAt` ile birlikte reddedilir).

Açık riskler: fiyatların oyun hissi kullanıcı testine bağlı (ölçümler yolculuğu içermez); düz aşağı (~90°) bakışta salyangoz kabuğu kareyi kaplıyor (D06.0.1'den beri, Sv1'de de); salyangoz yan dizilim render'ında ayak altı boşluğu; salyangoz tutuş araması kare başına ≤ 29 aday (ayırma yok). Kullanıcı kabulü bekleniyor; D06.2 başlamadı.

## 28 | ATL-DEV01: Geliştirici Modu (07.12.2026)
Kullanım kılavuzu `docs/ATL-DEV01_Gelistirici_Modu.md`, komut ekleme düzeni `Assets/Atlantis/DevTools/README.md`.

**Yapı.** `Atlantis.DevTools` (Runtime/Editor/Tests) ayrı derleme; `defineConstraints: UNITY_EDITOR || ATLANTIS_DEV`. Oyun derlemeleri DevTools'a başvurmaz; Core/Player'daki `DevToolsAccess` köprüleri DevTools yokken etkisizdir. **Atlantis → Build Developer Build** (`DeveloperBuild.BuildWindows64`) yalnız o build için `extraScriptingDefines = ATLANTIS_DEV` ekler; ProjectSettings sembolleri değişmez. Normal `-buildWindows64Player` çıktısında `Atlantis.DevTools.dll` yok (doğrulandı). Panel F10 (IMGUI), `PlayerInputReader` menü kapısıyla girdileri durdurur; kategoriler Ekonomi, Canlılar, Oyuncu, Dünya, Kayıt; komutlar `DevSession` kaydında (sekme, etiket, eylem, `enabled`, `confirm`), oyuncu anahtarları `DevToggle`.

**Kayıt güvenliği.** Komutlar yalnız izole `-atlantisSaveRoot` kökünde etkin; Editor'de izole kök yoksa kilitli. Kayıt yazıcısı her yazımda benzersiz `CreateNew` geçici dosya kullanır (tüm kökler); izole köklerde ek olarak yeniden ayrıştırma noktası ve çoklu sabit bağlantı reddedilir (oyuncunun junction ile taşınmış varsayılan kökü normal çalışır). Test kaydını sıfırlama: dünya klasörü kök içinde benzersiz adla taşınır, yazıcı kapanır, sahne yeniden yüklenir; taşıma veya yükleme başlatma başarısızsa geri alınır ve yeniden denenebilir. Yıkıcı işlemler (bakiye sıfırlama, seviye düşürme, kazı alanı sıfırlama, tortu boşaltma, kayıt sıfırlama) ikinci tıklamayla onaylanır. Otomasyon (`-atlantisDevPanel`, `-atlantisDevCommand`) kayıtları salt okunur açar.

**Oyun kodu dokunuşları.** Ekonomi değişimi mevcut yenileme olayına bağlandı; tüm yükseltmeler mağaza yan etkileri ve "upgrade" hedefiyle uygulanır; canlı seviye sınırı yayında 3, geliştirici build'inde veri uzunluğu; basınç bağışıklığı hasar bayrağını da bastırır; tortu hesabı test tortusunu ayrı izler. Normal oyun davranışı DevTools kapalıyken değişmez.

**Standart (yol haritasına işlendi).** Her yeni görev, test için gereken kontrolleri Developer Panel'e ekler ve görev kartı/rapor bunu listeler.

**Doğrulama (4ca0ebb).** EditMode 416/417 (sembolik bağlantı testi bu makinede yetki yok, Win32 1314, atlandı; sabit bağlantı testi geçti). PlayMode 331/331: batchmode 326/331, kalan 5 `Cursor.lockState` testi simge durumundaki pencereli Editor'de 5/5; D06.1 regresyonu dahil. `P06_LockedSaveRetriesAfterRelease` benzersiz geçici dosyalar nedeniyle ana kaydı değiştirmeye kapatarak kilitler. Geliştirici build'i `Builds/ATL-DEV01` (etiket `ATL-DEV01 · 4ca0ebb`, `Gelistirici_Modu.cmd`) ve normal build PASS. Build smoke (izole kök): beş sekme görüntüsü `Builds/Reports/DEV01`, komut dizisi `money.add.100000`, `creatures.crab.level.3`, `creatures.snail.unlock`, `creatures.snail.level.3`, `world.teleport.largeDig`, `world.teleport.deepHoard` başarılı, bilinmeyen komut reddedildi. Ajanlar: developer-79594e (4 tur), debugger-01ab53; inceleme reviewer-272e33 (FAIL: 1 P1 bağlantılı geçici dosya, 3 P2, 3 P3 → düzeltildi), reviewer-d8fc57 (FAIL: 2 P2, 1 P3 → düzeltildi), reviewer-b52153 son fark PASS.

**Kullanıcı kabulü (08.12.2026):** DEV01 ve D06.1 kullanıcı manuel testinde 8/8 PASS; push e2a9978.

Açık risk (korunuyor): sembolik bağlantı güvenlik testi (`LinkedSaveFileCannotModifyADummyLiveSave`, symlink varyantı) bu makinede yetki olmadığı için atlanıyor (Win32 1314); yetkili ortamda koşulmalı; sprint anahtarı şu an davranış değiştirmez (sprint sınırsız). Silinen `InitTestScene2b953c98…unity`: gölge kopya sorgusu reddedildi, Dosya Geçmişi kapalı, proje OneDrive dışında, Temp/Library kopyası yok; Unity Test Framework'ün otomatik ürettiği geçici sahneydi, kurtarılamadı; yerinde boş sahne ve özgün `.meta` duruyor, kullanıcı dosyalarına dokunulmadı.

## 29 | ATL-D06.2: komutla çalışan canlılar (08.12.2026)
Durum: uygulandı; kullanıcı kabul etti ve push edildi (08.12.2026). D06.3 başlamadı.

**Aşama.** Kazıcı Yengeç ve Emici Salyangoz için Seviye 4 "Orta" (Orta Kazıcı 5000, Orta Emici 4000; `CreatureGrowthDefinition.CommandLevel = 4`). Elde kullanım Sv 3 modeli ve değerleriyle sürer (`LastHandLevel = 3`); Sv 1–3 davranışı ve D06.1 testleri değişmedi. Sv 4 sahaya konulabilen dünya canlısını açar.

**Durum makinesi.** `CreatureCompanion` (Player/Runtime), durumlar `CompanionState`: Elde (Held), Takip ediyor (Following), Hedefe ilerliyor (MovingToTarget), Kazıyor (Digging), Bekliyor (Waiting), Geri dönüyor (Returning). Geçişler `ChangeState` ile tek yerden; her geçiş `[CreatureCompanion]` günlüğüne ve gerekirse gerekçeyle (Dolu, Ulaşılamıyor, Çalışma alanı tamamlandı…) HUD'a yazılır. Komutlar `CompanionOrder`: Takip et, Burayı kaz, Bekle, Geri çağır, Eline al; menü G (`CreatureCommands` eylemi; Q manta komutu olarak kalır), `CreatureCompanionCommands` yönetir. Kapasite sağlayıcısı `CompanionCapacity` = 2 (D07 gemisi buna bağlanacak).

**Hedef ve hareket.** Kazı hedefi oyuncunun nişanından `ExcavationTool.DescribeAim(..., groundProbe: true)` ile çözülür: el aleti erişimi yerine 20 m komut menzili (`CompanionCommandRange`); alan, kilit, kaya/sert katman, giriş noktası ve dolu/korunan kontrolleri korunur. Geçersiz hedef nedenini söyler ("Kazı alanı dışında", "Menzil dışı", "Sert zemin…", "Eserin çevresinde kazı durdu"...). Canlı her karede zemine ışın atar, eğim sınırı ve kapsül taramasıyla engel/kaya içinden geçmez, yüzmez, gömülmez; çukurdan dönüşte kenar arar. Hedef rotası süre ve ilerleme sınırıyla durur ("Hedefe ulaşılamıyor" → Bekliyor); sonsuz arama yok. Takipte hedef oyuncuyla hareket ettiği için durma sınırı uygulanmaz; 12 m'den uzak kalan canlı oyuncunun yanına yeniden yerleşir, yer bulunamazsa yürümeye devam eder.

**Kazı.** Mevcut kazı altyapısı (`ExcavationSite`, kazı maskeleri, `ExcavationState`) aynen kullanılır; vuruş animasyonun temas karesinde uygulanır (yengeç DigStrike f12 / DigHold f9, salyangoz SuckStart f14). Çalışma alanı nişan noktası çevresinde dört nokta; fırça yarıçapı (`WorkRadius`, arcade maskede `ArcadeRadius`) ile yayılır ve halka gösterilir. 40 boş vuruştan sonra sonraki noktaya geçer veya "Çalışma alanı tamamlandı" ile durur. Oyuncu elindeki canlıyla aynı anda kazabilir; iki kazı aynı alan durumunu sırayla değiştirir.

**Tortu.** Her canlının kendi `SedimentStock`'u: yengeç 300 L, salyangoz 600 L. Dolunca durur, "… dolu · 600/600 L" bildirir. Aktarma elle: canlıya bakıp E ile oyuncuya; otomatik aktarma, hortum, üretim hattı yok. Tortu ne kaybolur ne çoğalır (test: kaldırılan = canlı stoku + oyuncu stoku + dağılan).

**Görsel.** Sv 4 modelleri Blender betikleriyle (`build_crab.py`/`build_snail.py --level 4`), yengeç 26.488 / salyangoz 27.948 üçgen; yeni `Walk` ve `Swim` klipleri, dönüş `Walk` kullanır (Art Bible §5). HUD'da ayrı canlı paneli: durum ve doluluk çubuğu, panel metne göre genişler. Aşağı bakarken elde salyangozun ekranı kapatması düzeltildi (`AtlanteanCharacter` tutuş eğimi).

**Kayıt.** Sahiplik ve seviye mevcut büyüme kaydında; canlı tortusu yeni alanla kaydedilir, eski kayıtlar sıfır tortuyla göç eder (`SaveValidator`). Yüklemede canlılar güvenli başlangıç için Elde durumunda başlar. D06.0.1 kaydı build'de yüklendi (LoadedMain, 0 istisna).

**Geliştirici Modu (DEV01 standardı).** Canlılar sekmesine: Sv 4'ü ücretsiz açma, sahaya koyma/geri çağırma, anlık durum, tortu doldur/boşalt, birlikte kazı testi, konum sıfırlama. Otomasyon komutları `creatures.<crab|snail>.companion.deploy|recall|resetPosition|fill|empty|digTogether|lookAt|digAhead`; `-atlantisDevPerf <1–300 sn>` geliştirici komutlarından sonra kare süresi örnekler (`[DevMode] perf …`). Gerçek kayıt yalıtımı ve yayın dışlaması korunur. Build `DeveloperBuild.BuildWindows64D062` → `Builds/ATL-D06.2`, başlatıcı `Canli_Komut_Testi.cmd` (`-atlantisSaveRoot "%~dp0KomutKayit"`).

**Doğrulama (0d6d74f).** EditMode 425/426 (sembolik bağlantı testi atlandı, Win32 1314). PlayMode 347/347 (batchmode 342, kalan 5 `Cursor.lockState` testi simge durumundaki pencereli Editor'de 5/5). Geliştirici build'i `ATL-D06.2 · 0d6d74f` PASS; normal build PASS, `Atlantis.DevTools.dll` yok. Build smoke (izole kök): yengeç ve salyangoz Elde → Takip → Hedefe → Kazıyor → Bekliyor (Dolu); iki canlı birlikte sahada; eski kayıt yüklendi; 0 istisna. Görüntüler `Builds/Reports/D06.2` (oyun içi 6, Blender Sv 1–4 dizileri ve Sv 4 eylem render'ları). Performans (1600×900 pencere, simge durumunda, 64 m kazı alanı, 30 sn, `-atlantisDevPerf`; ort. FPS / 1 %-düşük / p99): 6f22245'te canlısız 565,8 / 333,0 / 2,67 ms, yengeç kazarken + salyangoz sahada 480,4 / 282,2 / 3,12 ms; 0d6d74f'te aynı ölçüm 454,5 / 120,9 / 4,65 ms ve 300,6 / 153,1 / 5,69 ms. Makine yükü ölçümler arasında değişiyor (canlısız taban da düştü); iki canlıyla p99 6 ms altında, 60 FPS hedefinin çok üstünde.

**Ajanlar ve inceleme.** Codex developer-0adce6 (çekirdek, 4 tur), developer-7de71c (sanat ve entegrasyon); developer-939f96 Codex çalışma alanının kredisi bittiği için çalışmadı, sonraki düzeltmeleri Claude yaptı. Bağımsız inceleme salt okunur Claude alt ajanlarıyla: tur 1 FAIL (2 P2: takip hızlı oyuncuda duruyordu, Burayı kaz 3 m el erişimiyle sınırlıydı; P3'ler) → düzeltildi; tur 2 PASS (P1/P2 yok), iki P3 (yakalama başarısızsa donma, boş vuruş sayacının noktalar arası taşınması) ayrıca düzeltildi ve yakalama testi eklendi.

Açık riskler:
- Sembolik bağlantı güvenlik testi bu makinede atlanıyor (Win32 1314).
- G komut menüsünün gamepad bağlantısı yok.
- HUD canlı paneli her OnGUI olayında metin üretiyor (küçük GC baskısı).
- Kaya kontrolü çalışma noktası yerine canlı gövdesi altında.
- Takip rotası yerel bir duvara takılırsa oyuncu 12 m uzaklaşana kadar itmeye devam eder; yakalama yerleştirmesi yerleşme animasyonunu yeniden oynatır (görsel).
- Yengeç boş alanda 40 vuruş (~28 sn) bekleyip durur.
- Sv 4 fiyatları (5000/4000) uzun oyunda ölçülmedi; dengeleme kullanıcı oyununa bağlı.
- Codex kredisi bitti; sonraki görevlerde ajan devri bu düzelene kadar sınırlı.

## 30 | ATL-D06.2.1: canlı tutuşu düzeltmesi (08.12.2026)
Durum: uygulandı; kullanıcı kabul etti ve push edildi (08.12.2026). D06.3 başlamadı. Kaynak: kullanıcı manuel testinde canlı tutuşu FAIL (kollar/eller iç içe, salyangoz kabuğu görüşü kapatıyor, kazı yüzeyine yönelim zayıf, Sv 4 elde doğal değil).

**Elde tutuş (Sv 1–3).** `AtlanteanCharacter.Hold` yeniden yazıldı (eski açıya özel düzeltme yığını kaldırıldı). Kamera-göreli: canlının merkezi ekranın sağ alt bölgesine (görünüm 0,66 / 0,27; derinlik boy × 2, 0,32–0,5 m) konur, gövde kazı noktasına en çok 35° eğilir, çalışan eklem (yengeç kıskaç kolu, salyangoz huni) kalanını döner (dinlenmede %60, vuruş/emişte tam, en çok 90°); yengeç vuruşta hedefe 0,10 m hamle yapar. Tutuş noktaları canlıya ve seviyeye özgüdür: `CreatureToolVisual.MeasureHold` dinlenme mesh'inden göbeği, gövde genişliğini ve merkezi ölçer; avuçlar alt yanlara, gövde merkezinin biraz gerisine konur ve gövde kemiğine bağlıdır (canlının animasyonuyla oynar). `SetGripSpacing` iki avucun en az bir el genişliği aralıkla ve yanlardan %30 el dışarıda durmasını sağlar. Kollar iki kemikli IK ile çözülür: dirsekler aşağı ve dışa, el yazılı tutuş klibinin önkola göre bükümünü korur, avuç yalnız önkol dönüşüyle (en çok 80°) canlının yanına çevrilir; erişim tahmini düz bilekle yapılır (Equip gibi bükük klipler canlıyı ekrandan çekmez). Kısa kollar nedeniyle 0°'de eller alt kenardadır; 45°'de canlı avuçlar üzerinde durduğundan yukarıdan bilezikler görünür, 67°'den itibaren eller yanlarda açıkça görünür (yan görünüm `Builds/Reports/D06.2.1/08`).

**Nişan noktası.** Dik bakışta (bakış aşağı > 0,6) gövde 0,2 × ölçek geri kayar, düz bakışta 0,08 × ölçek öne eğilir; yalnız görsel, çarpışma ve nişan ışını değişmez. Oyunun bakış sınırı 85°'dir; prob 90°'yi de doğrular. Test, kamera near-clip düzleminden (0,05 m) başlayan merkez ışının canlı, kollar ve gövde mesh'lerine çarpmadığını her tür, Sv 1–3 ve 0/45/67/85° için (24 durum) ve 85°'de aktif kazı/emişte doğrular.

**Sv 4 yalnız sahada.** `ExcavationTool.IsFieldOnly`: Sv 4 canlının yuvası kilitli ("Orta boy · G ile sahaya koy"), satın alınca canlı elden çıkar ve sıradaki kullanılabilir alete (yoksa dedektöre) geçilir; kilitli yuvalı eski kayıtlar da aynı yedek seçime düşer. `Topla` (eski "Eline al") canlıyı yanına alır, durum metni "Yanında"; el aleti seçmez. G menüsü, tortu, kapasite 2 ve kayıt D06.2 ile aynı.

**D06.2 açık riskleri.** Takip: hareket 2 sn'de 0,15 m'nin altındaysa sapma yönü değişir, ikinci tıkanmada canlı oyuncunun yanındaki beş aday noktadan ilk uygun olana yerleşir (duvar cebi ve iki yanı kapalı testleri). Boş kazı: değişiklik olmayan vuruşlar deneme sayısı yerine 4 sn ile sınırlı (yengeçte ~28 sn → 4 sn). Kaya kontrolü canlı gövdesi altında değil çalışma noktasında; kayada sonraki noktaya geçer, yoksa "Sert zemin" ile durur.

**Geliştirici Modu.** Canlılar: "Elde tut" (Sv 4'te nedeniyle reddeder, panel açıkken çalışır), "Topla"; sahadaki Sv 4 canlı toplanmadan seviye düşürülemez. Oyuncu: "Aşağı bak 0°/45°/67°/85°". Otomasyon `creatures.<sp>.hold`, `creatures.<sp>.companion.pickUp`, `player.look.<0|45|67|85>`. `-atlantisProbePitch` 0–90; 20° altında prob kazı beklemez, yalnız tutuş görüntüsü alır. Build `DeveloperBuild.BuildWindows64D0621` → `Builds/ATL-D06.2.1`, başlatıcı `Canli_Tutus_Testi.cmd` (`-atlantisSaveRoot "%~dp0TutusKayit"`).

**Doğrulama (c7c4913).** EditMode 422/423 (sembolik bağlantı testi atlandı, Win32 1314). PlayMode 380/380: batchmode 374, 5 `Cursor.lockState` testi pencereli Editor'de 5/5, near-clip düzeltmesinden sonra nişan testleri 28/28. Geliştirici build'i `ATL-D06.2.1 · c7c4913` PASS, normal build PASS ve `Atlantis.DevTools.dll` içermiyor. Gerçek oyun kamerasından iki tür × Sv 1–3 × 0/45/67/85/90° = 30 görüntü, saha + elde görüntüsü, yan görünüm ve D06.2 öncesi karşılaştırması `Builds/Reports/D06.2.1`. Build smoke: Sv 4 yengeç "Elde tut"u reddetti, sahada Takip → Hedefe → Kazıyor → Bekliyor (Dolu), Sv 1 salyangoz elde; D06.2 test kaydı yüklendi; 0 istisna. Performans (prob, 1600×900, 30 koşu): ort. 433 FPS (en düşük koşu 343), p99 ort. 3,86 ms; D06.2 tabanı aynı problarda 347 FPS / 4,9 ms (gerileme yok, makine yükü değişken).

**Ajanlar ve inceleme.** Uygulama Claude (Codex kredisi o sırada yoktu), inceleme düzeltmeleri Codex developer-f9d406. Bağımsız inceleme Codex reviewer-abf053: tur 1 FAIL (4 P2: sahadaki Sv 4'ü Sv 3'e düşürme, panel açıkken "Elde tut", eski kayıtta kilitli yuva, tek yerleşim noktası; P3'ler) → düzeltildi; tur 2 PASS (P1/P2 yok), P3 olan geliştirici seçim yolu yalnız geliştirici build'ine alındı.

Açık riskler:
- Kollar kısa (erişim 0,405 m): 0°'de eller ekran alt kenarında; 45°'de eller canlının altında kalır, yalnız bilezikler görünür. Karakter modellemesi geldiğinde tutuş yeniden ayarlanmalı.
- Dik bakışta oyuncunun ayakları ve kemeri ekranın alt-orta kısmında görünür (nişan noktasını kapatmaz).
- El bükümü önkol yeniden yönlenmeden önce hesaplanıyor; üç geçiş yakınsatıyor ama yazılı bilek açısı birkaç derece kayabilir (P3).
- Sv 3→4 satın almanın süren bir vuruş sırasında tortu sonucu ayrıca test edilmedi (vuruş `Stop()` ile iptal edilir).
- Ekipman probu 45°/67°/90°'de ara sıra "Kazı alanı dışında" ile aktif kare yakalayamıyor (prob konumlandırması; oyun davranışı değil). 20° prob eşiği sahnedeki erişimle değil sabit açıyla.
- Sembolik bağlantı güvenlik testi bu makinede atlanıyor (Win32 1314); G menüsü gamepad bağlantısı ve HUD OnGUI metin üretimi D06.2'den açık.

**Kapanış (ATL-D06.3 başında, 08.12.2026).** Kullanıcı D06.2.1'i kabul edip push etti ve devam onayı verdi; ayrıntılı manuel test sonuçları verilmedi, bu yüzden manuel kriterler PASS olarak kaydedilmedi. Git: main = origin/main = 68ecff6, çalışma ağacında yalnız kullanıcıya ait dosyalar. ATL-ART01 karakter çalışması ayrı worktree'de (`feature/atl-art01-characters`); D06.3 geçici karakterle sürer. Sv 3→4 vuruş iptali tortu testi D06.3'te kapatılacak.

## 31 | ATL-D06.3: binilebilir Seviye 5 canlılar (08.12.2026)
Durum: uygulandı; kullanıcı kabul etti ve push edildi (08.12.2026); devamı §31.1 kabul edildi ve push edildi (09.12.2026). D07 başlamadı. Karakter geçici (ATL-ART01 ayrı worktree'de, dokunulmadı).

**Seviye 5 verisi.** `CreatureGrowthDefinition.RideLevel = 5`, `CreatureGrowthLevel.rideable`; release MaxLevel = min(seviye sayısı, 5). Mevcut Sv 1–4 verisi ve fiyatları değişmedi; L5 mevcut asset'lere eklendi (`CreatureToolSetup.SetupGrowth`), prefab'lar `Setup Rideable Creature Tools` (yalnız Sv 5 üretir), ikonlar `Bake Rideable Creature Icons`.

| Canlı | Sv | Ad | Fiyat | Güç | Genişlik | Hız | Yürüme m/sn | Kazı aralığı | Kapasite |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|
| Yengeç | 4 | Orta Kazıcı | 5.000 | 1,75 | 1,4 | 1,4 | 3,6 | 0,7 sn | 300 L |
| Yengeç | 5 | Dev Binek Kazıcı | 12.000 | 3,2 | 2,6 | 1,0 | 4,5 | 0,9 sn | 1.500 L |
| Salyangoz | 4 | Orta Emici | 4.000 | 1,6 | 1,45 | 1,5 | 3,25 | 0,10 sn | 600 L |
| Salyangoz | 5 | Dev Binek Emici | 10.000 | 2,6 | 2,3 | 1,8 | 3,8 | 0,10 sn | 3.000 L |

**Model.** Blender `--level 5` (Art/Creatures/README): yengeç 29.448 üçgen / 42 kemik / 3,905 × 3,806 × 1,574 m, salyangoz 36.280 / 32 / 2,432 × 3,603 × 1,787 m; `Seat` soketi (yengeç Body (0, 0.01, 1.08), salyangoz Spine.02 (0, 0.775, 1.192)); 2K atlaslar; L1–L4 çıktılarının 155 dosyası SHA-256 ile değişmedi.

**Binme.** `CompanionState.Ridden`. Sv 5 sahadaki canlıda E istemi "Bin"; binince oyuncunun yüzme ve CharacterController'ı kapanır, `PlayerInteractor.Override` canlı, oyuncu her karede `Seat`'e eşitlenir, el aletleri kullanılamaz, geçici karakter oturur. Kamera: FirstPersonLook bakışı korunur, kamera pivotun arkasına/üstüne yerel ofset (canlı boyuna göre), SphereCast (0,3 m) ile engel/zeminde kısalır, SmoothDamp; HeadLayer görünür; inince yerel konum/rotasyon, cullingMask ve pitch sınırı geri gelir. İniş E ile; yanlar/arka/üst aday noktaları zemin, engel ve sınırla denetlenir. Ölüm, yeniden doğma, kontrol noktasına dönüş, kayıt yükleme, F10 ışınlanma, Topla/Geri çağır, seviye değişimi ve bileşen kapanışı güvenli inişe zorlar (inceleme tüm çıkış yollarını izledi). Binme durumu kaydedilmez; yüklemede canlı "Yanında". Binilen canlıya G komutu verilince önce iner (kazı hedefi önce doğrulanır).

**Sürüş.** Hareket kamera yaw'ına göre, dönüş 240°/sn, Shift ×1,3; zemin takibi (`TryRideGround` kazı derinliğinin üstünden yoklar), adım payı 0,42 m, Space ile 1,5 m'ye kadar kenar sıçrayışı (bkz. 31.2); geniş kapsül (yengeç 1,25 m, salyangoz 1,05 m) duvar/kaya içinden geçmez; dünya sınırı aşılmaz. Kazı alanı yüzeyleri (kendi çukuru) iki yönde de yürünebilir (adım payı geçerli), doğal arazide eğim sınırı (normal.y ≥ 0,67) korunur; yerleşme adımı bir adım payından fazla yükselmez (çıkıntı üstüne fırlamaz).

**Binek kazısı.** Mevcut deformasyon (`site.Dig`, L5 CompanionTool). Yengeç: sol tık vuruşu başlatır, temas karesinde kıskaç önündeki noktada tek kazı; basılı tutunca ardışık vuruşlar. Salyangoz: basılıyken 0,10 sn aralıkla ağız önünde emiş; hareket ettikçe şerit; emiş parçacıkları ağız soketine yönelir. Dolu depoda kazı durur ve "Dolu · X/Y L" bildirir. Tortu muhasebesi: kaldırılan = canlı stoku + dağılan (test). G menüsünde "Tortuyu al" (tüm türler; Sv 4'te E de çalışır) oyuncu stoku sınırı ve bölge kayıtlarıyla aktarır.

**Kazı hızı ölçümü** (Equipment Playground, 60 fps sabit adım, aynı istasyon, `DigRatesAcrossHandFieldAndRideLevels`): yengeç elde Sv 3 132 L/sn, sahada Sv 4 63 L/sn, binilen Sv 5 386 L/sn (1.500 L ≈ 4 sn); salyangoz 1.608 / 494 / 1.652 L/sn (3.000 L ≈ 2 sn; istasyon yamasının kum arzı sınırlıyor olabilir). Oyun arcade profilde (1 kg/L) her seviyede hızlı. **Lojistik darboğaz:** oyuncu taşıma stoku 600 L, tekne deposu 4.800 L, eleme 600 L / 24 sn = 25 L/sn, yıkama oluğu 2.400 L / 12 sn = 200 L/sn. Sv 5'in doluluğu (1.500/3.000 L) 3–5 manuel aktarma + tekne turu gerektirir; kazı hızı işleme hızını 2–60 kat aşar. Darboğaz kazı değil, aktarma ve tekne işlemedir; hortum/gemi/otomasyon kapsam dışı (D07+).

**Geliştirici Modu.** Canlılar: Sv 5 düğmeleri (MaxLevel ile), "Binilebilir canlı oluştur" (Sv 5'e çıkarır ve sahaya koyar), "Bin" (yanındaki canlıyı önce koyar), "İn", "12 sn sür ve kaz" (yalnız geliştirici build'i), konum sıfırlama, tortu doldur/boşalt; özet satırı hız, güç, genişlik, aralık ve kapasiteyi gösterir. Otomasyon `creatures.<sp>.ride.spawn|mount|dismount|autoDrive`. Build `DeveloperBuild.BuildWindows64D063` → `Builds/ATL-D06.3`, `Binilebilir_Canli_Testi.cmd` (`-atlantisSaveRoot "%~dp0BinekKayit"`).

**Doğrulama (d526c7c).** EditMode 428/429 (symlink testi atlandı). PlayMode 393: batchmode 388 + 5 `Cursor.lockState` testi pencereli 5/5; inceleme düzeltmelerinden sonra binek/canlı/DevTools testleri 138/139 (kalan tek hata aynı cursor testi, pencereli geçti). Testler: iki türde binme/inme, kamera üçüncü şahıs ve geri dönüş, kamera duvar arkasına geçmez, yön takibi, duvarda durma, eğim, dört yönde çukurdan çıkış, kazı temas karesi, şerit emiş, tortu muhasebesi, dolu depo, G aktarımı, eş zamanlı kazı, ölüm/ışınlanma/Topla/Geri çağır/kayıt-yükleme sırasında iniş, Sv 3→4 vuruş iptali tortusu, Sv 4/5 kayıt kapasitesi. Geliştirici build'i `ATL-D06.3 · d526c7c` PASS; normal build PASS, `Atlantis.DevTools.dll` yok. Build smoke (izole kök, Coral Gardens büyük kazı alanı): iki türde bin → 12 sn sür ve kaz, video ve kareler `Builds/Reports/D06.3`; D06.2 test kaydı yüklendi; 0 istisna. Performans (1600×900, 64 m kazı alanı, 12 sn, `-atlantisDevPerf`): canlısız 359,6 FPS / 1 %-düşük 219,9 / p99 4,12 ms; yengeç sürüş+kazı 357,3 / 196,9 / 4,18 ms; salyangoz sürüş+emiş 303,5 / 177,7 / 5,00 ms; yengeç binilirken Sv 4 salyangoz kazıyor 337,6 / 180,6 / 4,71 ms.

**Ajanlar ve inceleme.** Sanat Codex developer-427673; kod Codex developer-6c054c (2 tur); ardından Codex çalışma alanı kredisi bitti, kalan düzeltmeler (yengecin kendi çukurunda durması, HUD çakışması, inceleme P2'leri) Claude. Bağımsız inceleme Codex kredisi olmadığı için salt okunur Claude alt ajanı: PASS (P1 yok), 3 P2 (dik iniş her yerde, derin çukurda kalma, çıkıntı üstüne yerleşme) ve G kazı sırası P3'ü düzeltildi.

Açık riskler:
- Kazı hızları arcade profilde çok yüksek; Sv 5 deposu 2–4 sn'de doluyor, aktarma ve tekne işleme darboğaz. Fiyat/kapasite oynanışla ayarlanmalı; ekonomi bütçe testi Sv 5 fiyatları için örneklem genişletilerek geçirildi (52.000 → 100.000 L) — bilinçli denge kararı olarak kullanıcı onayı gerekir.
- Salyangoz Sv 5 kabuğu yandan basık/silindir gibi okunuyor; görsel onay gerekiyor. Yengeç kepçesi gövdeden büyük (bilinçli abartı).
- Binici kapsül açıklığı binerken denetlenmiyor (alçak çıkıntı altında baş geometriye girebilir; iniş "Burada inilemez" diyebilir, kilit değil). Zorunlu inişte çıkış kapalıysa oyuncu binmeden önceki noktaya veya kontrol noktasına alınır.
- 1,5 m'den derin kendi çukurunda çıkış kazı yüzeyinin eğimine dayanır; 3–4 m'lik çukur testi yok.
- Pencere/menü açıkken inme yolu yalnız dolaylı test edildi; sahne boşaltılırken binme testi yok.
- Codex kredisi bitti; D06.3 bağımsız incelemesi Codex Reviewer değil Claude alt ajanı.
- D06.2'den: symlink testi, G menüsü gamepad bağlantısı, HUD OnGUI metin üretimi.

### 31.1 | ATL-D06.3 devamı (09.12.2026)
Durum: uygulandı; kullanıcı kabul etti ve push edildi (09.12.2026); kalan tırmanış sonrası iniş uç durumları açık risk olarak kabul edildi. D07 başlamadı. Başlangıç doğrulaması: `main` = `origin/main` = `eb58160`, D06.3 build'i mevcuttu; tamamlanmış işler yeniden yapılmadı. ATL-ART01/02 (Nerisi) kabul edildi, ATL-ART03 Codex'in `feature/atl-art01-characters` worktree'sinde sürüyor; o dala, worktree'ye ve Codex'in Unity oturumuna dokunulmadı. Geçici karakterle devam edildi.

**Karakterden bağımsız binme bağlantısı.** Oynanış (`Atlantis.Player`) karakter kemiklerini okumaz: `IRiderVisual.SeatedEyeHeight` arayüzü Player'da, uygulaması görsel katmanda (`AtlanteanPlayerVisual`). Oturan göz yüksekliği karakterin kendi rig'inden ölçülür (Humanoid `LeftEye`/`RightEye` ortalaması, yoksa `Head`, eksi `Hips`, artı prefab başına `AtlanteanCharacter.seatClearance`); gövde uyumu da ölçülen göz yüksekliğini kullanır (ölçüm yoksa 1,055 m). Kamera odağı `Seat + SeatedEyeHeight` (arayüz yoksa 0,45 m). Birleşme sözleşmesi `docs/ATL-ART03_Entegrasyon_Notlari.md`: oyuncu görsel modeli, Animator durumları, oturma noktaları, kamera geçişleri, el IK ve ekipman tutuşları, kontrol listesi.

**Codex inceleme düzeltmeleri** (reviewer-041fd2 4 tur, reviewer-6a8105 2 tur; düzeltmeler Codex developer-7d7ae8 ve Claude):
- P1 Alt+Tab sonrası binek kilidi: çark tuş bırakma denetimi binerken ve G menüsü açıkken de çalışır.
- Binmeden önce basılı tutulan sol tuş kazı/emiş başlatmaz; binek üzerinde yeni basış gerekir.
- F10 "Bin" uygunluğu yerleştirmeden önce denetler, başarısızsa yerleştirmeyi geri alır.
- Tırmanış sonu: dik doğal yüzeyde asılı kalma yerine güvenli iniş araması (zemin, eğim, kapsül boşluğu); bulunamazsa zorunlu iniş ve toplama. Tırmanış sonrası bir adımdan büyük düşüşte varıştaki kapsül, bir adım ve eğime göre (`radius / normal.y`) yükseltilmiş haliyle tüm collider'larla denetlenir; normal yürüyüş dar kendi hendeğine girebilir (aksi halde yengecin kendi çukuru önünde durma hatası geri gelir).
- Zorunlu inişte kamera konum/rotasyon, maske, pitch, yüzme, kapsül ve etkileşim sahibi aynı oyuncu örneğinde birlikte test edilir.

**Doğrulama (83c44c2).** EditMode 428/429 (symlink atlandı). PlayMode 401/401 (396 batchmode + 5 `Cursor.lockState` pencereli). Yeni testler: odak kaybı sonrası sürüş/kazı, G menüsünde odak sonrası tortu aktarımı, yeni basış kuralı (iki tür), tırmanış başlangıcı kapalıyken güvenli iniş, 21°/47,5° eğim kabul ve 0,8 m sırt ret, oturan göz yüksekliği aralığı. Geliştirici build'i `ATL-D06.3 · 83c44c2` PASS; normal build PASS, `Atlantis.DevTools.dll` yok. Smoke (izole kök, büyük kazı alanı): iki türde bin → 12 sn sür ve kaz, video ve kareler `Builds/Reports/D06.3`; D06.2 test kaydı yüklendi; 0 istisna. Performans (1600×900, 64 m alan, 12 sn): canlısız 512,9 FPS / 1 %-düşük 296,6 / p99 3,03 ms; yengeç sürüş+kazı 467,8 / 258,5 / 3,29 ms; salyangoz 452,3 / 242,5 / 3,41 ms; yengeç binilirken Sv 4 salyangoz kazıyor 483,5 / 263,9 / 3,16 ms.

**Son durum (e67c926).** Tırmanış sonrası iniş denetimi: varış kapsülü bir adım ve eğim kadar yükseltilip tüm collider'larla denetlenir; ek olarak ayak izi, kazı zemininde yayımlanmış collider'dan her grid tepe noktasında (mesh ile aynı üçgenler), doğal zeminde halka örnekleriyle, ayakların ve destek düzleminin bir adım üstünde zemin olup olmadığına bakılır (rampa dibi kabul). Testler: 21°/47,5° eğim kabul, 0,8 m ve yükseltilmiş kapsül dışındaki 0,6 m sırt ret, gerçek kazı yamasında geniş çukur merkezi kabul/duvar yanı ret, 45° rampa dibi kabul. EditMode 428/429, PlayMode 403/403 (398 batchmode + 5 pencereli). Build `ATL-D06.3 · e67c926`, normal build'de DevTools yok, smoke 0 istisna, yengeç 488,7 / salyangoz 480,0 FPS (p99 3,28 / 3,23 ms), D06.2 kaydı yüklendi.

**Bağımsız Codex incelemesi.** reviewer-041fd2 (4 tur) ve reviewer-6a8105 (4 tur). Kapanan: P1 Alt+Tab binek kilidi; binmeden önce basılı tuş, F10 Bin geri alma, tırmanış sonu asılı kalma, kurtarma inişinde engel içine yerleşme, G menüsünde odak sonrası tortu aktarımı, rampa dibi yanlış ret, doğal zeminde halka denetiminin atlanması, grid/collider uyumsuzluğu. Son turda kalan (düzeltilmeden önce raporlandı, bir kısmı e67c926'da kapandı): yalnız tırmanış sonrası iniş kurtarmasında, geniş binek kapsülünün aynı kazı mesh'indeki çok dar bir çıkıntıyla birkaç santimetrelik geometrik uç durumları (kenar ortasında eşik interpolasyonu ~6 cm). Sonuç görsel gömülmedir; kontrol kilitlenmez, E ile inme ve Topla çalışır.

Açık riskler (31'e ek):
- Codex reviewer-6a8105 dördüncü turda FAIL verdi; e67c926 düzeltmeleri bağımsız olarak yeniden incelenmedi. Kalan sınıf (büyük binek kapsülü ile aynı kazı mesh'i arasındaki görsel kesişim) normal yürüyüşte de vardır; kalıcı çözüm büyük canlılar için çok noktalı ayak desteği/özel çarpışma görevi olarak önerilir.
- Göz yüksekliği farklı oranlı bir rig ile görsel doğrulanmadı (Nerisi birleşmesinde kontrol listesi).

### 31.2 | ATL-D06.3 kenar sıçrayışı ve Unity 6000.6.5f1 (09.12.2026)
Durum: uygulandı; kullanıcı kabul etti ve push edildi (`837a68f..9d552e5`, 09.12.2026). D07 başlamadı. ART03 worktree'sine ve dalına dokunulmadı.

**Neden.** e67c926 incelemesi (reviewer-0510fe) yine tırmanış sonrası iniş aramasında iki P2 buldu; dokuz turda her seferinde daha dar geometrik uç durumlar çıktı. Kullanıcı kararıyla havaya kalkıp iniş arayan tırmanış kaldırıldı; yerine kalkmadan önce bütünüyle denetlenen kenar sıçrayışı geldi.

**Kenar sıçrayışı (`CreatureCompanion`).**
- Space'in basıldığı karede (Ascend eylemi, `PlayerInputReader.AscendPressed`) ve canlı zemindeyken, hareket yönünde (yoksa baktığı yönde) R..2R+1 m arası 0,25 m adımla bir adımdan yüksek, en çok 1,5 m yüksek, yürünebilir zemin aranır; gövde kenarın en az R/2 içine oturmalıdır.
- `LandingClear`: iniş düzlemine hizalı, ayak izini kapsayan kare kutu (yarım genişlik R), adım yüksekliğinden gövde boyuna kadar; zemin dahil herhangi bir collider inişi reddeder. Bilerek tutucu: yanlış ret kabul, yanlış kabul değil.
- Yol: yukarı ve yatay parçalar `Blocked(..., strict: true)` ile (başlangıçta zaten temas edilenler dışında zemin dahil her temas engeldir); son 0,12 m'lik iniş kutu ve iniş desteği ile kapsanır.
- Sıçrayış sırasında yalnız hareketli engeller denetlenir. Son karede iniş, `PlaceOn`'un kullanacağı yükseklikte yeniden denetlenir (kazı ile >5 cm değişim, eğim, kutu); değiştiyse iptal.
- İptal: kalkış noktası hâlâ destekli ve boşsa (`StartStillFits`) oraya dönülür; değilse canlı toplanır (`Hold`). Binicili ve binicisiz aynı.
- Sıçrayış sırasında binilemez. Havadaki basış kuyruğa alınmaz; Ctrl bırakmak veya menüyü kapatmak basış sayılmaz.
- Silinen: `RimAboveStep`, `FootprintAboveSupport`, `RecoverClimbLanding`, `TryClimbLanding`, havadaki serbest alçalış dalları.

**Unity 6000.6.5f1.** 6000.3.9f1 makineden kaldırılmıştı; kullanıcı kararıyla proje yükseltildi. Paketler: Input System 1.20.0, URP 17.6.0, Test Framework 1.8.0, Timeline 6.6.0, uGUI 2.6.0. API geçişleri: `GetInstanceID` → `GetEntityId` (sahip kimliği metni; sıralama `EntityId.ToULong`), `Scene.handle` → `SceneHandle`, `Physics.BakeMesh(EntityId, …)`. Input System 1.20, değiştirilen `HideAndDontSave` ayar nesnesini yok eder; test yardımcıları (`PlayModeInputSettings`, `DeveloperPanelTests`) orijinali ve kopyayı `DontSave` ile korur. İlk build URP ayarlarını yeniden yazdı (iki etkin olmayan, betiği kalmamış volume bileşeni referansı düştü; görsel değişiklik yok). `ProjectSettings/EditorSettings.asset` kullanıcının değişikliği olarak commit dışı kaldı.

**İlk doğrulama (fceebdf, 6000.6.5f1).** EditMode 428/429 (symlink atlandı). PlayMode 401/401: son kodla 396 batchmode + 5 `Cursor.lockState` testi pencereli; G menüsü durumu eklendikten sonra `Ride|Ledge` 20/20. Geliştirici build'i `ATL-D06.3 · 67a0fbd` PASS; normal build PASS, `Atlantis.DevTools.dll` yok. Smoke (izole kök, büyük kazı alanı): iki türde bin → 12 sn sür ve kaz, 0 istisna; D06.2 test kaydı yüklendi. Video ve kareler `Builds/Reports/D06.3/ride_{crab,snail}_67a0fbd*`. Performans (1600×900, 64 m alan, 12 sn, iki koşu; dizüstü ısı/arka plan nedeniyle oynak): canlısız 360–438 FPS, yengeç sürüş+kazı 323–356 FPS (p99 4,7–6,6 ms), salyangoz 331–433 FPS (p99 3,8–5,0 ms), eski kayıt 284–368 FPS; eş zamanlı (yengeç Sv 5 binili sürüş+kazı, salyangoz Sv 4 sahada önde kazı) 217–259 FPS, p99 5,4–8,8 ms, iki canlı da deposunu doldurdu (1500/1500 L, 600/600 L; kare `Builds/Reports/D06.3/together_67a0fbd_last.png`); 50 ms'yi aşan kare yok. Son ağaç `4536353`: EditMode 428/429, PlayMode 403/403 (398 batchmode + 5 pencereli). 6000.3.9f1 ölçümleriyle (488/480 FPS) doğrudan karşılaştırılamaz: motor sürümü değişti.

**Bağımsız Codex incelemesi.** reviewer-0510fe: tur 1 (e67c926) FAIL 2 P2; tur 2 (kenar sıçrayışı) FAIL 4 P2 + 1 P3 (iptal dönüşü, kazı sırasında iniş, yatay rota temasları, havada tekrar binme); tur 3 FAIL 2 P2 + 1 P3 (binicisiz iptal, tolerans içi iniş + alçak levha, Ctrl bırakma); tur 4 **PASS** (P3: menü kapanışında basılı Space). Son değişiklik için yeni reviewer-57b273 **PASS** (P3: G menüsü testi; eklendi ve geçti).

**Sıçrayış ortasında ölüm ve kayıt (ATL-D06.3-T1).** Kabulden sonra Codex Developer (developer-84eaad, 3 tur) iki PlayMode testi ekledi: `RideLedgeHopSurvivesDeathMidHop` (ölüm anında canlı binili ve kalkıştan >0,1 m yukarıda; dalgıç canlanır, canlı kenara x > 1,865 m'den içeri ya da kalkışa iner, altında oyunun zemin saydığı yüzey ≤0,1 m, yeniden binilir) ve `RideLedgeHopIsClosedBySaveAndLoad` (F5'ten kayıt yazılana kadar her karede canlı binili ve havada; yüklemede `Held`, tortu korunur, yeniden konuşlandırınca yerde ve binilebilir). Ortak yardımcılar `CreateRideLedge`, `StartRideLedgeHop`, `WaitForRideHopToEnd`. Bağımsız Codex Reviewer reviewer-f23a02: tur 1 FAIL 2 P2 (ölçüm yeterince sıkı değil), tur 2 FAIL 1 P2, tur 3 **PASS** (P3: F5 öncesi sabit bir kare bekleme sıçrayış hızına bağlı). Unity 6000.6.5f1 `Ride|Ledge` 22/22.

Açık riskler:
- Kenar sıçrayışı tutucudur: kenar dibinde rampa veya duvara 1,4R'den yakın iniş reddedilir; oyuncu biraz ilerleyip yeniden dener.
- Normal yürüyüşteki büyük kapsül ile aynı kazı mesh'i arasındaki görsel kesişim sınıfı (31.1) yürüyüşte duruyor; büyük canlılar için çok noktalı ayak desteği ayrı görev önerisidir.
- ART03 birleşmesi aynı Unity yükseltmesini ve API geçişlerini gerektirir (`docs/ATL-ART03_Entegrasyon_Notlari.md` §7).

## 32 | ATL-D06.3.1: binek hareketi, animasyon ve tortu dengesi (10.12.2026)
Durum: uygulandı, commit edildi (`4ca9599`, `f8f1123`, `9529f49`, `fceebdf`, `d517411`, `fd00821`, `54c1c4c`, `ead0524`, `f569c99`); kullanıcı kabul etti ve push edildi (`5e6d02e..f569c99`, 10.12.2026). D07 başlamadı. Uygulama Codex Developer (developer-c86b56 demo, developer-02cffe hareket, developer-08047a ölçüm, developer-20781e denge, developer-540459 ve developer-eecf4d inceleme düzeltmeleri) ve Codex Debugger (debugger-169e2c chunk sınırı), bağımsız inceleme Codex Reviewer (reviewer-6d3425 4 tur, reviewer-c45003). Not: `fd00821` ve `54c1c4c` paralel bir oturum (ATL-INT01 devri) tarafından bu dala commit edildi.

**Sorun.** D06.3 elle testinde: yengeç yan yan gidiyordu (binilen yengeç yürürken model −90° dönüp yan yürüyüş klibini oynatıyordu), sürüş kameraya göreliydi (S canlıyı 180° döndürüp kameraya doğru yürütüyordu), salyangozun yönü ve hissi kötüydü; ayrıca tek kazı girdisi depoyu dolduruyordu. Model eksenleri doğruydu: `CreatureToolSetup.FaceForward` yengeçte kıskaç (Scoop−Grip), salyangozda emiş ağzı yönünü +Z yapar; prefab/FBX değişmedi.

**Hareket (yalnız binilen Sv 5).** Tank kontrol: W/S canlının kendi forward'ı boyunca ileri/geri (geri ×0,55, gövde dönmez), A/D yerinde dönüş (yengeç 95°/sn, salyangoz 75°/sn, açısal ivme 400°/sn²), W/S + A/D yay, girişsiz durur; hızlanma ≈0,45 sn, yavaşlama ≈0,25 sn, Shift ileri ×1,3. Traversal korunur (Blocked, adım, kazı yüzeyi, sınır); küçük otomatik hop geri sürüşte de çalışır ve kalkış yaw'ını korur; Space kenar sıçrayışı yalnız ileri. Kamera canlının dönüşünü fare ofsetiyle taşır; yalnız hareket sırasında 1 sn bakış girdisi yoksa 90°/sn ile arkaya döner; bakış canlıyı döndürmez. Sv 1–4 ve sahadaki canlılar eski hareketini korur.

**Animasyon.** Yengeç: binilirken model −90° dönmez; her bacak kendi ayak hızına göre (ileri, geri, yerinde dönüş teğeti) adımlar, duruşta ped dünyada sabit; tek uzun karede tam döngü aşılsa da yeniden basar; kazarken bacaklar yürümeye devam eder. Salyangoz: glide fazı işaretli (geri giderken ters), yerinde dönüşte ilerler, boyun/baş dönüşe ≤18° eşlik eder, emiş baş/ağız katmanında glide üstüne tek graph değerlendirmesiyle karışır, duruşta 0,18 sn'de dinlenmeye geçer.

**Tortu dengesi.** Büyük kazı alanında (Prototype_CoralGardens, 64×64 m) ölçüldü (`LargeDigBalanceAcrossCreatureLevels`, `[Explicit]` rapor testi). Kök neden kazı maskesi hacmiydi (çift işleme yok): Sv5 yengeç vuruşu ≈657 L / 1.500 L, Sv5 salyangoz 0,1 sn tiki ≈1.964 L / 3.000 L, elde Sv1 salyangoz 1.588 L/sn. Hacim modeli: yengeç vuruşu ≈ taban × power × width², salyangoz tiki ≈ taban × power × speed × width². Değişiklikler: `Tool_Shovel` arcade derinliği 0,18 → 0,11 m; `Tool_Vacuum` yarıçap 1,4 → 0,9 m, tik derinliği 10 → 0,32 mm (kesirli mm taşınır). Yengeç seviyeyle derinleşir (power 1/1,10/1,25/1,58/1,83, width ≤1,5); salyangoz genişler (width 1/1,10/1,20/1,60/1,80; Sv5 aralık 0,40 sn, power/speed 3,50). Kapasite yalnız arttı (eski kayıtlar geçerli): Sv4 yengeç/salyangoz 300/600 → 6.000/7.200 L, Sv5 1.500/3.000 → 16.000/21.000 L. Fiyatlar, mineraller, işleme hızları değişmedi. Sv1–3 elde oyuncu çantasına kazar; hedefler çanta I/II/III (600/1.200/2.400 L) ile eşlenir.

| Tür / Sv | Kapasite L | Vuruş/tik L (önce → sonra) | Debi L/sn (önce → sonra) | Dolum sn (önce → sonra) | Gelir para/dk (sonra, teorik) |
|---|---:|---:|---:|---:|---:|
| Yengeç 1 (elde) | 600 | 30,1 → 18,4 | 39 → 24,0 | 15 → 25,9 | 817 |
| Yengeç 2 | 1.200 | 59,3 → 22,3 | 89 → 29,2 | 6,8* → 41,9 | 993 |
| Yengeç 3 | 2.400 | 104 → 28,0 | 177 → 39,3 | 3,4* → 62,7 | 1.338 |
| Yengeç 4 (saha) | 300 → 6.000 | 104 → 42,4 | 125 → 50,9 | 1,7 → 126,4 | 1.732 |
| Yengeç 5 (binek) | 1.500 → 16.000 | 657 → 76,4 | (rota sınırı) → 84,0 | ~4 → 211,9 | 2.859 |
| Salyangoz 1 (elde) | 600 | 79,4 → 1,15 | 1.588 → 24,0 | 0,38 → 25,0 | 816 |
| Salyangoz 2 | 1.200 | 186 → 1,56 | 3.716 → 29,5 | 0,16* → 40,4 | 1.003 |
| Salyangoz 3 | 2.400 | 401 → 1,91 | 8.013 → 40,4 | 0,08* → 59,3 | 1.373 |
| Salyangoz 4 (saha) | 600 → 7.200 | 401 → 38,7 | 601 → 58,1 | 0,73 → 133,6 | 1.976 |
| Salyangoz 5 (binek) | 3.000 → 21.000 | 1.964 → 48,1 | 15.921 → 109,7 | 0,73 → 184,8 | 3.731 |
(* önce: 600 L çantayla.) Gelir = debi × 60 × 0,567 para/L (LargeDig dağılımı); gerçek gelir işleme ve taşımayla sınırlı. Dolu depoyu işleme: oluk 200 L/sn ile Sv5 80–105 sn, elek 25 L/sn ile 11–14 dk. Sv5 saha kazısı Sv4'ten zayıf değil (tik 48,1 > 38,7 L; yengeç vuruşu 76,5 > 42,4 L).

**Dolu depo.** Canlı stokları zaten taşmasızdı. Kullanıcı kararı (10.12.2026): büyük kazı alanında da dolu çantayla kazı durur, zemin alçalmaz, kum atılmaz ("Dolu"); D05'in taşma atma ayarı kapatıldı (sahne + builder). GDD D05 satırı güncellendi. Eski kayıtlardaki `DispersedGrams` korunur.

**F10.** Canlılar sekmesinde etkin kazıcının depo/kapasite, son 5 sn debi ve dolum tahmini (ölçümde depo dolarsa "doygun"); `creatures.<tür>.ride.measure` 10 sn sür+kaz ölçümü; `creatures.<tür>.ride.demo` 26 sn sabit manevra; `world.teleport.largeDigCenter`.

**D07 için tekne gereksinimi (belge; geliştirilmedi).** Teknenin ham tortu deposu 4.800 L, Sv5 deposu 16.000–21.000 L: tek Sv5 yükü bile sığmaz. Bugün aktarım canlı → oyuncu çantası (G) → tekne (E): bir Sv5 yükü çanta III ile 7–9, çanta I ile 27–35 tur. Gereksinim: ham depo ≥ 21.000 L (tam Sv5 yükü), tercihen 25.000 L; canlıdan tekneye doğrudan boşaltma (lojistik/otomasyon aşamasına aittir, yol haritası numaralandırması kullanıcı ile netleşmeli: yol haritasında D07 "Canlılar", D08 "Otomasyon"); işleme en az oluk düzeyinde (200 L/sn → 21.000 L ≈ 105 sn).

**İlk doğrulama (fceebdf, 6000.6.5f1).** EditMode 429/430 (symlink atlandı). PlayMode tam koşu 417/424: 5 `Cursor.lockState` (pencereli 5/5) + bir salyangoz binek testi (0,4 sn tik ve 4 m yama nedeniyle beklemesi zaman tabanlı yapıldı, sürüşte ≥1 temas; sonra geçti), 1 `[Explicit]` atlandı. Ölçüm testi 12/12 PASS. Build `ATL-D06.3.1 · fceebdf` (`Builds/ATL-D06.3.1/Binek_Hareket_Testi.cmd`), normal build'de DevTools yok, eski D06.2 kaydı yüklendi, 0 istisna. Performans (1600×900, 12 sn, iki koşu; paralel ajan yükü nedeniyle oynak): canlısız 338–575, yengeç demo 392–505, salyangoz demo 448–510, yengeç binilirken Sv4 salyangoz kazıyor 324–330 FPS; p99 ≤ 6,7 ms. Önce/sonra videoları `Builds/Reports/D06.3.1/` (`before_*_demo_4ca9599.mp4`, `after_*_demo_fceebdf.mp4`, kare tabloları).

**Kazı chunk sınırı (gerçek oynanış hatası).** Sıkılaştırılan ölçüm, binilen yengecin büyük alanın kuzey şeridinde açık yolda durduğunu ortaya çıkardı: kazı zemini ~17 cm alçalınca geniş kapsül ayakları sınırı geçmeden komşu kazı chunk collider'ına değiyor, `Blocked` yalnız ayak altındaki collider'ı muaf tuttuğu için sürüş kesiliyordu. Düzeltme (`fd00821`, `ead0524`): aynı kazı alanının komşu chunk'ları adım payı içinde destek; yükseltilmiş kapsül adım boyunca süpürülür ve varışta denetlenir (`LargeDigMountedCrabCrossesNorthStripWhileDigging`, `RideCrabSprintStopsAtRidgeBehindAdjacentChunkLipAndCanReverse`). Daha sıkı yükseklik alanı denetimi denendi, kuzey şeridindeki 45 cm'lik köşe yüzünden takılmayı geri getirdi; kullanıcı kararıyla (10.12.2026) `ead0524` korundu.

**Son doğrulama (ead0524).** EditMode 429/430; PlayMode 427/428 (422 batchmode + 5 `Cursor.lockState` pencereli, 1 `[Explicit]` atlandı); ölçüm 12/12, yengeç Sv5 binek gerçek dolum 211,9 sn (15 şerit), salyangoz 184,8 sn. Build `ATL-D06.3.1 · ead0524` (`Builds/ATL-D06.3.1/Binek_Hareket_Testi.cmd`): smoke 0 istisna, eski D06.2 kaydı yüklendi, normal build'de DevTools yok; yengeç demo 315 FPS, yengeç binilirken Sv4 salyangoz kazıyor 346 FPS (p99 5,6 ms). Son videolar `Builds/Reports/D06.3.1/after_*_demo_ead0524.mp4`.

Açık riskler: reviewer-c45003 P2 (kabul edilen risk) — nadir bir geometride (komşu chunk'ta alçak dudağın hemen arkasında ~0,8 m sırt) sprintteki yengeç gövdesi bir an kuma kısmen girebilir; kilitlenme yok, geri çıkış çalışır; kalıcı çözüm büyük canlılar için çok noktalı ayak desteği. Hareket ve animasyon hissini kullanıcı elle onaylamalı; salyangoz boyun bükümü arkadan zor görünür; kamera kelp yapraklarının içinden geçer (bitkilerin çarpışma kutusu yok); D07 tekne kapasitesi yapılana kadar Sv5 yükünü boşaltmak çok tur ister.

**Kapanış ölçümü (6000.6.5f1).** Büyük Kazı raporundaki 12 satır kendi hedeflerini karşıladı. Sıfırdan dolum süresi yengeç bineğinde 211,9 sn, salyangoz bineğinde 184,8 sn ölçüldü. Sv 5 saha dolum rotalarında yengeç bir hedefe ulaşamadı, salyangoz yaklaşma süresini aştı. Saha karşılaştırmasının ayrı vuruş ve debi örnekleri geçti. Son başarılı kesiden sonra depo yeni bir kesiyi karşılayamazsa, artık boş gram kalsa bile binek aynı karede doygunluk bildirir. [ATL-INT01 devir notu](ATL-D06.3.1_Entegrasyon_Notlari.md).

## 33 | ATL-A01: dinamik arka plan müziği (10.12.2026)
Durum: uygulandı, commit edildi (`a442da0`); kullanıcı kabul etti ve push edildi (`ba3a284..a442da0`, 11.12.2026). Uygulama ve inceleme Claude (kullanıcı isteğiyle Codex kullanılmadı); bağımsız Codex incelemesi yapılmadı.

**Varlıklar.** `Assets/Audio/Music/`: `Where the Ocean Sleeps.wav` (Surface), `Beneath the Blue.wav` (Underwater), `Echoes of a Forgotten World.wav` (AncientRuins); kaynak: kullanıcının Suno ile ürettiği parçalar (`AtlantisMusics.zip`, 10.12.2026), 48 kHz 16 bit stereo, 3–3,5 dk. Kullanım hakkı kullanıcının Suno hesabının koşullarına bağlıdır (ticari kullanım için ücretli plan gerekir); son onay kullanıcıda. Import: Streaming, Vorbis %80, stereo, Preserve Sample Rate. `MusicImport` (AssetPostprocessor) bu klasöre yeni eklenen dosyalara aynı ayarı ilk importta uygular; sonraki Inspector değişiklikleri korunur.

**Mixer.** `Assets/Audio/AtlantisMixer.mixer`: Master → Music, SFX, Ambience; açık parametreler `MasterVolume`, `MusicVolume`, `SFXVolume`, `AmbienceVolume` (dB). Müzik Music grubuna, `AmbientAudio` döngüleri Ambience'a, Presentation efektleri (`EquipmentEffects`, `ExcavationEffects`, `SalvageEffects`) SFX'e yönlenir. Ducking yok: müzik efektleri bastırmaz, kaynak seviyesi 0,55. `DiverInstruments` (Player) ve sahneye kayıtlı karakter seçimi sesleri doğrudan dinleyiciye gider. Mixer Unity'nin iç `AudioMixerController` API'siyle (`MusicSetup`) üretilir; Unity'nin mixer üretimi için public API'si yok.

**MusicManager** (`Presentation/Runtime/Audio`). Tek örnek: `Instance`; ikinci örnek Awake'te kendini yok eder; kök nesne `DontDestroyOnLoad`. `Assets/Audio/MusicManager.prefab` CharacterSelection ve Prototype_CoralGardens sahnelerinde (doğrudan Coral Gardens açılışı da müzikli); sahne geçişinde ilk örnek kalır. İki AudioSource arasında eşit güçlü (sin) crossfade, varsayılan 8 sn (Inspector `crossfadeSeconds`). Kategori başına istenen sayıda parça (Inspector dizileri); aynı kategoride art arda aynı parça seçilmez (tek parça hariç). Kurallar: aynı kategori isteği çalanı yeniden başlatmaz; geçiş sırasında yeni istek sessiz olan kaynağı yeniden kullanır, yüksek olan sönmeye devam eder (en çok iki kaynak); parça doğal bittiğinde isteğe bağlı 30–60 sn sessizlik, ortam değişikliği sessizliği bekletmez; parçası olmayan kategori çalanı söndürür, hata vermez. Zaman `unscaledDeltaTime` (duraklatma menüsünde müzik sürer, `ignoreListenerPause`). Her karede arama veya allocation yok: oyuncu kamerası bulunana kadar saniyede bir `FindAnyObjectByType<AudioListener>` ve `<PlayerVitals>`; izlenen kamera yok olunca (sahne değişimi) hemen. Sahnede AudioListener yokken müzik duraklar (parça bitmiş sayılmaz), dinleyici gelince kaldığı yerden sürer; böylece dinleyicisiz test sahnelerinde Unity'nin "no audio listeners" logu oluşmaz.

**Kategori seçimi.** Dinleyici yerel oyuncunun kamerasıdır (`SetListener` ile değiştirilebilir; ileride her istemci kendi oyuncusunu izler, ağ entegrasyonu yok). `MusicEnvironment`: göz yüzeyin 0,6 m altına inince su altı, 0,25 m üstüne çıkınca yüzey (histerezis); yeni kategori 2,5 sn sürmeden müzik değişmez (yüzeyde batıp çıkma müziği değiştirmez). Öncelik AncientRuins > Underwater > Surface (enum sırası). `MusicZone`: kendi transform'unda kutu, aktif bölgeler statik listede. Coral Gardens'ta `Music Zone - Ancient Ruins` (-80, 60) merkezli 64 × 88 × 64 m, tavanı yüzeyin 2 m altında (tekne müziği değişmez). Yeni bulunan dinleyici ortamını beklemeden alır: oyuncu teknenin yanında suda başlar (göz y ≈ −1,65), bu yüzden Coral Gardens Underwater ile açılır; karakter seçimi Surface (`startCategory`) çalar.

**Ses ayarı.** Projede ses ayarı sistemi yoktu; `MusicManager.GetVolume/SetVolume(AudioChannel, 0–1)` PlayerPrefs'te (`Atlantis.Audio.Volume.<Kanal>`) saklanır, mixer'a dB olarak uygulanır (mixer yoksa müzik kaynakları ölçeklenir); kayıt dosyasına girmez. Duraklatma menüsünde "Müzik sesi" kaydırıcısı (fare); geliştirici build'inde altında çalan kategori ve parça. Gamepad ile kaydırıcı ayarı yok.

**Low-pass.** İsteğe bağlı (`underwaterLowPass`, varsayılan kapalı): müzik nesnesindeki `AudioLowPassFilter` su altında `underwaterCutoff` (2.500 Hz) değerine, yüzeyde 22.000 Hz'e yumuşak geçer; yalnız müzik kaynaklarını etkiler.

**Editor.** `Atlantis/Audio/Set Up Music` (batch: `MusicSetup.SetUpBatch`) import ayarlarını, mixer'ı, prefab'ı ve iki sahnedeki nesneleri kurar; sahne builder'ları (`PrototypeCoralGardensBuilder`, `CharacterSelectionSetup`) yeniden kurulumda `MusicSetup.AddToScene` çağırır. Sahneler 6000.6 ile kaydedilince ParticleSystem yeniden serileştirmesi oluştuğundan commit'e yalnız yeni nesneler YAML olarak eklendi.

**Testler.** EditMode `MusicTests` 9 (öncelik, histerezis, yerleşme, bölge kutusu, dB, import, mixer grupları, prefab, sahneler). PlayMode `MusicPlayModeTests` 11 (tekil örnek ve DontDestroyOnLoad, 8 sn crossfade, aynı kategori, geçiş içinde istekler, eksik parçalar, sessizlik ve ortam değişikliği, mixer ses ayarı, mixersiz ses, dinleyici ortamı ve bölge, dinleyicisiz duraklama, low-pass) ve `CoralGardensPlayModeTests.MusicFollowsTheDiverAndMarksTheRuins`.

**Doğrulama (6000.6.5f1).** EditMode 438/439 (1 `[Explicit]` atlandı). PlayMode 440/441: 435 batchmode + 5 `Cursor.lockState` pencereli, 1 `[Explicit]` atlandı. İlk tam koşuda kalıcı MusicManager dinleyicisiz test sahnelerinde "no audio listeners" logu üretip `LogAssert.NoUnexpectedReceived` kullanan 2 testi düşürdü; dinleyicisiz duraklama ile düzeldi. Build `Builds/ATL-A01/Muzik_Testi.cmd` (`MuzikKayit` izole kayıt). Performans (1600×900, Coral Gardens başlangıcı, 12 sn, iki tur, A01 ↔ INT01 aynı içerik müziksiz): A01 190,7 / 172,1 FPS, INT01 187,8 / 183,3 FPS; p99 8,2–9,0 ms ↔ 8,4–11,0 ms; Gen0 GC 13–15 ↔ 15; fark ölçüm gürültüsü içinde, 0 istisna. Bellek: müzik streaming, iki kaynak.

Açık: elle dinleme kabulü (geçiş hissi, ses seviyesi 0,55, ruins kutusunun sınırları); gamepad ile müzik sesi ayarı yok; `DiverInstruments` ve karakter seçimi sesleri mixer'a yönlenmiyor; low-pass varsayılan kapalı; Suno kullanım hakkı kullanıcı onayında.

## 34 | ATL-C01: v2 sadeleştirme — teslimde para, eski sistemler kapalı (12.12.2026)
Durum: kullanıcı elle kabul testi başarılı (12.12.2026), push edildi. Kaynak: GDD v2.0 §00, kullanıcı kararı 12.12.2026.

Kapsam: kum teslim edilince doğrudan ortak bakiyeye para (§05); eleme ve eski satış akışı aktif oyunda kapalı; mekanik ekipman mağazadan, HUD'dan ve ekipman seçiminden gizli; oksijen, basınç ve ölüm aktif oyunda kapalı; hazine, kurtarma, ipucu ve crafting görevleri ana oynanıştan çıkar; yeni başlangıç görevleri. Eski sistemler fiziksel olarak silinmez, kayıt uyumu korunur. Balina ve yeni canlı bu görevde yok.

**Tek anahtar.** `Atlantis.Core.GameplayRules.LegacySystems` (statik, varsayılan `false` = v2). Eski sistemler yalnız bu bayrağa bakar; build ve normal oyunda kapalıdır. Eski regresyon testleri `SetUp`'ta açar, `TearDown`'da eski değere döndürür.

**Teslimde para.** `SedimentProcessing.Deliver`: oyuncu deposu gemi ham deposuna taşınır (`Deposit`), sonra tam litreler ödenir: `litre = ham gram / yoğunluk`, `bakiye += litre × pricePerLitre`. Ödenen gramlar ham depodan ve bölge kayıtlarından düşer, kayıt kütle defterinde `SedimentStock.DepositedGrams`'a yazılır (kütle korunur, kayıt doğrulaması geçer); eleme imleci ilerlemez. Litreden küçük artık ham depoda kalır, sonraki teslimde ödenir. Eski kayıttaki ham kum ilk teslimde aynı kuralla ödenir. `OperationEconomy.CreditIncome` (pozitif, taşma korumalı). `BoatSedimentDefinition.pricePerLitre` = 1 (taslak). Teslim mesajı: "Kum teslim edildi · N L · +para".

**Kapatılanlar (v2).** Eleme başlatma/tick/toplama, kargo ve mineral satışı, satış terminali; ekipman çarkı ve kısayollar yalnız yengeç ve salyangoz (dedektör, sonar, tarayıcı, mıknatıs, kesici, vinç, balon, su jeti, matkap seçilemez; sonar tuşu çalışmaz); mağaza yalnız canlı seviyeleri, `Upgrade_Vacuum` (salyangoz) ve `Upgrade_SedimentCarry`; `PlayerVitals` oksijen/basınç/sağlık güncellemesi durur (konum ve kontrol noktası sürer), ölüm ve risk eşyası kaybı yok, `VitalsHud` gizli; crafting ve envanter menüsü kapalı; manta ve köpek balığı pasif; `SalvageWorld.HideLegacyContent` sahne yüklenince (Awake sonrası, Start öncesi) kurtarma nesneleri, doğum noktaları, gömülü buluntular, balon rafları, teslim bölgeleri, ipucu/tablet/plan, tezgâh, kaynak düğümü, eleme istasyonları, satış terminali ve eğitim istasyonlarını kapatır; keşif hacimleri yalnız bileşen olarak kapanır (mimariyi kapatmamak için). Harita günlüğü ve POI listesi gizli.

**Kayıt uyumu.** Şema 7 değişmedi. v2'de kurtarılan eşya kimlikleri, konumlar, doğum noktası durumları, kurtarma çantaları, seçili eski alet ve eski hedefler yüklenir ve yeniden yazılırken korunur; eski davranış (bayrak açık) kargo kimliklerini önceki gibi birleştirir. `SaveValidator` eski ve yeni hedef kimliklerini kabul eder; yalnız eski hedef içeren listede `deliver` yeni kum hedefini tamamlamaz.

**Başlangıç görevleri.** `OperationGoals.Steps` = dig, deliver, upgrade_crab, buy_snail, dig_snail (Kum kaz / Kumu gemiye teslim et / Yengeci geliştir / Emici Salyangozu satın al / Salyangozla kum kaz). İşaretleme gerçek kazı (`ExcavationSite.Dig`, canlı kazısı dahil), teslim, mağaza alımı ve yüklemede mevcut seviyelerden gelir.

**Değişen dosyalar.** Core: `ExcavationState`, `SedimentProcessing`, `SaveValidator`, `OperationEconomy`, `OperationGoals` (GameplayRules). Player: `BoatSedimentDefinition/Processor`, `ExcavationSite`, `ExcavationTool`, `SedimentDepositZone`, `SedimentProcessingStation`, `BoatTerminal`, `BuriedSalvage`, `DiverEquipment`, `DiverInstruments`, `GameContent`, `PlayerExploration`, `PlayerInputReader`, `PlayerInventory`, `PlayerVitals`, `RecoveryBag`, `SalvageCarrier`, `SalvageSpawnPoint`, `SalvageWorld`. Creatures: `MantaCreature`, `SharkCreature`. Persistence: `SaveManager`. Presentation: `ExcavationHud`, `InventoryHud`, `MapHud`, `VitalsHud`. Data: `Boat_Sediment.asset`. DevTools: `DeveloperBuild` (C01 build). Sahne ve prefab dosyası değişmedi.

**Testler.** Yeni: `SedimentProcessingTests.V2DeliveryPaysWholeLitresAndCarriesRemainder`, `V2FirstDeliveryPaysSavedRawSandWithoutAdvancingLegacyBatches`; `EconomyTests` gelir ve kapalı satış; `SalvageTests.OperationGoalsAreOrderFreeMilestones` (yeni sıra; davranış tasarım gereği değişti); `CoralGardensPlayModeTests.V2CoralGardensHidesLegacyContentAndPaysWhenSandIsDelivered`, `V2ShopAndEquipmentSelectionOnlyOfferCreaturesAndSandCapacity`; `VitalsPlayModeTests.V2KeepsOxygenAndHealthWithoutDyingAtDepth`; şema 5 fixture testi v2 yüklemeyi de doğrular. Eski sistem testleri (eleme, kurtarma, ekipman, keşif, oksijen, crafting, manta, köpek balığı, kayıt) silinmedi; bayrağı açarak çalışır.

| Kontrol | Sonuç |
|---|---|
| EditMode | 442/443 PASS (1 açık atlama) |
| PlayMode | 443/444 PASS: 438 batchmode + 5 `Cursor.lockState` testi pencereli (bilinen batchmode sınırı), 1 açık atlama |
| Build | Windows x64 `Builds/ATL-C01/Kum_Teslim_Testi.cmd` PASS |
| Build smoke (Coral Gardens, 12 sn, 2 tur, A01 ile aynı koşul) | 0 istisna; C01 377/398 FPS, %1 low 219/243, p99 4,0/3,5 ms ↔ A01 342/314 FPS, %1 low 129/117, p99 6,4/5,8 ms |
| Kayıt smoke (build, izole kayıt, 2 açılış) | 0 istisna, şema 7 kayıt yazıldı; yükleme içeriği build'de doğrulanmadı (teslim + yeniden yükleme PlayMode testinde PASS) |

Süreç: Codex Developer (gpt-6.2-sol) uygulamayı yazdı; iki derleme hatası, iki test hatası ve vakum hedefinin işaretlenmesi Claude tarafından düzeltildi. Codex Reviewer turu "workspace is out of credits" hatasıyla yarıda kaldı; inceleme Claude tarafından yapıldı. Kullanıcı elle kabul testi 12.12.2026 başarılı.

Açık: kum litre fiyatı ve canlı fiyatları taslak; geliştirici komutlarıyla yapılan satın almalar komut sonrası otomatik kapanışta kayda yazılmıyor (önceden de böyle, C01 dışı); eğitim alanı sahnesi v2'de boş görünür (yalnız geliştirici/sahne argümanıyla açılır); canlı depoları hâlâ elle oyuncuya aktarılır (C02).

## 35 | ATL-C02: canlı filosu ve kazı otomasyonu (12.12.2026)
Durum: kullanıcı elle kabul testi 10/10 PASS (13.12.2026), push edildi. Kaynak: kullanıcı görevi 12.12.2026, GDD v2.0 §04 ve §06.

**Tür ve alet.** `CreatureGrowthDefinition` türdür. Yeni alan `role` (`Digger`, ileride `Hauler`); `kind` (kazı aleti) yalnız kazıcıda anlamlıdır. Tür adı, fiil ve dönüş hızı gibi yengeç/salyangoz koşulları türe/role göre okunur; balina `kind` gerektirmeden eklenebilir. Yeni veri: `fleetPrice` (ek canlı fiyatı, taslak). Ek canlılar `CreatureGrowthDefinition.CommandLevel` (Sv 4) ile başlar.

**Kimlik ve seviye.** Her canlı kalıcı, benzersiz kimlik taşır. Ana canlı kimliği tür kimliğidir (`creature.crab`, `creature.snail`; eski `companionSediment` ve `economy.upgrades` kayıtlarıyla uyum). Ek canlılar `creature.crab.2`, `creature.crab.3`… alır; numara tekrar kullanılmaz. Ana canlının seviyesi `OperationEconomy` seviye kaydında kalır (elde Sv 1–3 alet davranışı değişmez); ek canlıların seviyesi filo kaydındadır. Satın alma ve geliştirme tek atomik ekonomi işlemiyle yapılır; yetersiz bakiye veya tekrar istek ikinci ücret almaz. Sahadaki canlılar kimlikle tutulur (tür başına tek kayıt kalktı); `Get(kind)` ana canlıyı döndürür. C02'de sahadaki canlı sınırı yoktur (gemi kapasitesi C04).

**Kazı alanı.** Dikdörtgen, tek `ExcavationSite` içinde, dünya XZ merkezi ve boyutu; boyut sınırları veride (taslak). Alan, alet yarıçapına göre hücrelere bölünür. Canlı kendine en yakın açık ve başkasının almadığı hücreyi talep eder; hücre bir canlıya aittir, iş bitince veya iptalde bırakılır. Hücrede kazı `NothingToDig`, sert katman, korumalı alan, kilit veya uzun süre değişimsiz sonuç verirse hücre biter. Bütün hücreler bitince alan tamamlanır: canlılar bekler, oyuncuya bir kez bildirim gider. Biten hücreler kaydedilmez; yüklemede kazı zemini kayıtlı olduğu için hücreler kısa denemeyle yeniden biter. Alan zeminde yansıtılan çizgiyle gösterilir.

**Otomasyon döngüsü.** Görevli canlı: hücre talep et → yürü (kısa mesafe) → mevcut kazı komutuyla kaz (`ExcavationSite.Dig`, oyuncuyla aynı otorite) → dolunca teslime git → teslim et → alana dön → tekrar. Yürüme rotası kesilirse (mevcut `RouteProgress` iptali) canlı kuma gömülerek hedefe gider. Teslim ve dönüş her zaman kumun içinden yapılır: canlı modeli gizlenir, zeminde kum izi ilerler, yürüme hızıyla düz çizgide, zemin yüksekliğini izleyerek; yüzeye çıkma ve çukur duvarı tırmanma gerekmez. Canlılar birbirine çarpışma uygulamaz (model collider'ları kapalı, etkileşim tetikleyici); ayrışmayı hücre talebi sağlar.

**Teslim kabuğu.** `BoatSedimentProcessor`, geminin altındaki deniz tabanına (ışın) çalışma anında bir teslim noktası koyar; sahne dosyası değişmez. Canlı teslimi oyuncu teslimiyle aynı `SedimentProcessing.Deliver` kuralını kullanır: tam litre ödenir, artık gemide kalır. Gemi ham deposu kapasitesinden büyük canlı deposu, depo boşalana veya ilerleme durana kadar tekrar eden teslimle ödenir. Ödenen gramlar kayıtlı kütle defterine (oyuncu deposu `DepositedGrams`) yazılır; canlı deposunun kendi defteri kaydedilmediği için oraya yazılmaz.

**C03 balina bağlantısı.** Dolu kazıcının teslim hedefi tek bir seçim noktasında belirlenir (bugün en yakın teslim kabuğu). C03'te taşıyıcı tür bu seçime eklenir: kazıcı dolunca yakındaki boş taşıyıcı gelip `SedimentStock.TransferTo` ile kumu alır, kazıcı alanda kalır; taşıyıcı teslim kabuğuna gider. Bu görevde balina kodu yazılmaz.

**Yönetim ekranı (G).** Liste: ad ve tür, seviye, görev, kum doluluğu, durum; satır düğmeleri Görev ver, Geri çağır, Geliştir. Üstte: alan belirle, toplu görevlendir, toplu geri çağır. 50 canlıda kaydırmalı liste. Eski tek canlı komutları (takip, burayı kaz, topla, tortuyu al, binme) korunur.

**Kayıt.** İsteğe bağlı yeni alan (`fleet`): canlılar (kimlik, tür, numara, ek canlı seviyesi, konum ve yön, görev, alan kimliği) ve alanlar (kimlik, bölge, merkez, boyut). Canlı depoları mevcut `companionSediment` listesinde canlı kimliğiyle tutulur (kütle doğrulaması zaten sayıyor). Eski kayıtta `fleet` yoksa ana canlılar ekonomi seviyesinden ve eski depolardan kurulur. Şema 7 kalır.

**Testler.** Kimlik tekliği, satın alma/geliştirme tek ücret, hücre talebi tekliği ve alan tamamlanması, büyük depo teslim döngüsü ve kütle defteri (EditMode); tek canlı tam döngü (kaz → teslim → para → dönüş), görev iptali, toplu görev, kayıt ve yeniden yükleme, eski kayıt, 1/5/10/25/50 canlı stres ve kare süresi (PlayMode); mevcut regresyon. Canlı sayıları stres içindir, oyun sınırı değildir.

**Uygulama (12.12.2026).** Core: `CreatureFleet` (`FleetCreature`, `CreatureRole`), `DigArea` (hücre talebi, tamamlanma), `SedimentProcessing.DeliverCreatureStock`, `OperationEconomy.TrySpendForCreature`, `SaveData.fleet` (canlılar, alanlar, manuel kazı hedefi), `SaveValidator`. Oynanış: `CreatureCompanion` (otomasyon evreleri, gömülerek gitme, teslim yeniden denemesi, devre dışıda hücreyi bırakma, kayıttan geri yükleme), `CreatureCompanionCommands` (kimlikle filo, yönetim ekranı, alan yerleşimi, toplu komutlar, `CaptureFleet`), `CreatureDigArea` (çizgi gösterimi), `BoatSedimentProcessor` (çalışma anında teslim kabuğu, canlı teslimi), `BoatTerminal` (ek canlı satın alma, teklif kimliğiyle seçim), `PlayerInputReader` + `AtlantisControls` (kumanda LB+Y filo menüsü, D-pad alan boyutu, A/B onay/iptal), `DevCommands` (`creatures.crab.add`, `creatures.snail.add`, `fleet.stress.N`), `DeveloperBuild` (C02 build). Veri: `fleetPrice` yengeç 6.000, salyangoz 5.000 (taslak); alan boyutu 4–32 m, varsayılan 10 m; hücre aralığı alandaki en dar kazı fırçasından. Sahne ve prefab dosyası değişmedi.

**Claude kararları.** Canlı teslimleri her seferinde kayıt istemez: bekleyen istek en çok 5 sn'de bir tek kayda birleşir (`FleetSaveInterval`); tek anlık görüntü bakiye, artık, defter ve depoları birlikte yazar. Bu değişiklik 50 canlıda p99 kare süresini 112 ms'den 7 ms'ye indirdi. Kazının dikleştirdiği zeminde kaydedilen canlı yüklemede yerinde kalır (canlı zemin güncellemesiyle aynı kural).

| Kontrol | Sonuç |
|---|---|
| EditMode | 464/465 PASS (1 açık atlama) |
| PlayMode | 459/460 PASS: 454 batchmode + 5 `Cursor.lockState` testi pencereli, 1 açık atlama; son düzeltmeden sonra canlı fikstürleri 262/262 (imleç testi pencereli) |
| PlayMode stres (0,1 sn adım, 54 sn simülasyon; her canlı en az bir teslim) | 1: ort. 1,76 ms, p99 5,4 ms · 5: 1,84 / 5,3 · 10: 1,88 / 3,7 · 25: 2,13 / 7,2 · 50: 2,39 / 11,5; teslim 1/5/10/25/50, kütle korunumu ve tek ödeme PASS |
| Build | Windows x64 `Builds/ATL-C02/Canli_Filosu_Testi.cmd` PASS |
| Build performansı (Coral Gardens, 1600×900, 20 sn, `fleet.stress.N`) | 0: 356 FPS, p99 3,7 ms · 1: 313 / 4,7 · 5: 277 / 5,9 · 10: 238 / 6,7 · 25: 185 / 7,9 · 50: 136 FPS, %1 low 92, p99 9,9 ms; 0 istisna |

Süreç: Codex Developer (gpt-6.2-sol) bölüm A, bölüm B ve iki inceleme düzeltme turunu yazdı (4/4 tur). Codex Reviewer üç tur yaptı (ilk inceleme 11 bulgu, yeniden inceleme 7, son kontrol 3). Claude derleme/test hatalarını (CreatureRole ad alanı, boş companion dizisi doğrulaması, iki yükleme testi beklentisi, stres testindeki LogAssert), kayıt birleştirmeyi ve eğimde geri yüklemeyi düzeltti. Codex Desktop yapılandırmayı bir kez daha desteklenmeyen modele çevirdi; düzeltildi.

Bilinen sorunlar: (1) Yükleme anında devre dışı olan, sonra etkinleşen gemi işlemcisine yapılan canlı teslimi kayda yazılamayabilir (kayıt kurulumu ilk işlemciye bağlı); oyunda gemi hiç devre dışı kalmadığı için ulaşılmıyor. (2) Çapraz eğimde park edilmiş binek yüklemeden sonra yönünü hafifçe eğime göre çevirebilir (görsel). (3) Teslim kabuğu ilkel şekillerden geçici görsel. (4) Gömülerek gitme düz çizgidir, görsel izi basittir. (5) Kesin fiyat ve kapasite dengesi yapılmadı.


## 36 | ATL-C03: balina taşıma ve lojistik (13.12.2026)
Durum: ilk görsel kabul başarısız (13.12.2026), ATL-C03-R01 revizyonu kabul edildi (14.12.2026), push edildi. Kaynak: kullanıcı görevi 13.12.2026, GDD v2.0 §04 ve §06.

**Tür.** `Growth_Whale` (`creature.whale`, `role = Hauler`, kazı aleti yok). Balinanın elde aşaması ve "ana canlısı" yoktur: her balina filo canlısıdır (`creature.whale.1`, `.2`…; numara tekrar kullanılmaz), kendi seviyesiyle gelir. İlk ve sonraki balinalar `fleetPrice` ile alınır ve Sv 1 başlar; seviye geliştirme seviye fiyatıyla. Seviye verisi (`CreatureGrowthLevel`): fiyat, depo litresi, yüzme hızı, boy, prefab, ikon, `rideable`, yeni `multiPickup` (Sv 3+) ve `autoHaul` (Sv 4+). Taslak değerler: alış 8.000; Sv 2 4.000, Sv 3 8.000, Sv 4 15.000, Sv 5 30.000; depo 4.000 / 8.000 / 14.000 / 24.000 / 40.000 L; hız 5 / 6 / 7 / 8 / 9 m/s.

**Hareket.** Balina ayrı bir saha bileşeniyle (`WhaleCompanion`) suda üç boyutlu yüzer: hedefe yumuşak dönüşle ilerler, deniz tabanından en az bir mesafe ve su yüzeyinin altında bir pay korur, ileriye bakan tek ışın/küre sorgusuyla engelin üstünden geçer. Balinalar birbirine ve canlılara çarpışma uygulamaz. Yerde yürüyen canlı kodu (`CreatureCompanion`) değişmez.

**Toplama ve teslim.** Balina kazıcının yanına yaklaşınca kumu kısa bir akışla `SedimentStock.TransferTo` ile kendi deposuna alır; kazıcı `Digging` durumunda kalır. Aktarım para üretmez. Teslim: gemi altındaki teslim kabuğu, C02'deki `BoatSedimentProcessor.DeliverCompanion` (tam litre ödeme, artık gemide, ödenen gram oyuncu defterine, 5 sn kayıt birleştirme). Kütle: kazıcı + balina + oyuncu deposu + defter + gemi ham deposu + dağılan = kazılan.

**Lojistik.** Filo sahibi (`CreatureCompanionCommands`) kazıcı → balina rezervasyon tablosu tutar; bir kazıcıyı en çok bir balina hedefler. Otomatik balina (Sv 4+) kum taşıyan kazıcılar arasından doluluk oranı en yüksek olanı seçer (eşik veride, taslak %50; eşiği geçen yoksa en dolu), rezerve eder, gider, toplar. Sv 3+ balina deposunda yer kaldıkça en yakın uygun ikinci kazıcıya geçer; dolunca veya hedef kalmayınca teslim eder, sonra yeniden planlar. Hedef iptal, geri çağırma, kazıcının elde/binek/silinmiş olması veya süre aşımında (ulaşılamıyor) rezervasyon bırakılır ve yeniden planlanır. Dolan kazıcı: kendisine yönelmiş bir balina varsa en çok bekleme süresi (veride, taslak 20 sn) kadar alanda bekler ("Balina bekleniyor"), süre dolarsa veya balina yoksa C02 teslimine gider.

**Elle kontrol.** Komutlar: Takip et, Bekle, Geri çağır, Kum topla (Sv 1–2: en yakın kumlu kazıcı / nişan alınan kazıcı; Sv 3+: tur), Teslim et, Otomatik taşıma (Sv 4+). Sv 5 binek: mevcut binme kamerası ve girdisi yeniden kullanılır, yüzme yukarı/aşağı girdileriyle üç boyutlu sürüş; binekteyken kazıcıya yaklaşınca toplama, teslim kabuğunda teslim.

**Görsel.** Blender betiği `Art/Creatures/Source/build_whale.py --level 1..5` (mevcut `creature_pipeline.py` ortak araçları), mid poly, yengeç/salyangoz sanat yönü, 2K atlaslar, organik yüzgeç ve kuyruk; seviyeler boy, oran, renk ve ayrıntıda değişir. Klipler: Idle, Swim, Turn, Collect (ağız açılır, kum içe çekilir), Deliver (kum bırakma). Doluluk karın blendshape'i ile ve toplama/teslimde kum akışı parçacığıyla görünür. Sv 5 `Seat` soketi. Unity: `Assets/Atlantis/Content/Creatures/Whale`, prefab'lar, malzemeler, mağaza ikonları; karşılaştırmalı L1–L5 render.

**Kayıt.** Balinalar mevcut `fleet` bloğunda (kimlik, tür, numara, seviye, konum, yön, görev evresi, hedef kazıcı, otomatik bayrağı); depoları `companionSediment` içinde canlı kimliğiyle. Toplama/teslim adımları atomik olduğu için her an kaydetmek kum kaybı veya çift ödeme üretmez. C01/C02 kayıtları balinasız yüklenir; şema 7.

**Ölçüm.** Aynı alan, aynı kazıcı sayısı, aynı simüle süre: balinasız ve balinalı filoda teslim edilen kum (L/dk) ve kazıcıların kazıda geçirdiği süre oranı karşılaştırılır; 10/25/50 kazıcıyla kare süresi.

**Uygulama (13.12.2026).** Görsel: `Art/Creatures/Source/build_whale.py` (Blender 5.3.1, deterministik), beş `.blend`, `Assets/Atlantis/Content/Creatures/Whale` beş FBX + 15 2K atlas; L1 0,83×1,20×0,47 m 13.040 üçgen → L5 7,15×7,50×3,11 m 27.016 üçgen; 22–23 kemik; `BellyFull` blendshape, `MouthTip`, L5 `Seat`; klipler Idle, Swim, Turn, Collect (ağız açık k.19), Deliver (bırakma k.23). Renderlar `Art/Creatures/Renders/Whale` (L1–L5 ön/yan/üç çeyrek dizileri, seviye ve eylem görüntüleri). Mevcut 206 yengeç/salyangoz dosyası SHA-256 ile değişmedi. Unity: `CreatureToolSetup.SetupWhale` (prefab, malzeme, animator, `Growth_Whale.asset`, `GameContent` kaydı) ve `EquipmentIconBaker.BakeWhale` (beş ikon). Oynanış: `WhaleCompanion` (3B yüzme, tüm hareket için katı geometri taraması, deniz tabanı/yüzey sınırı, toplama/teslim, servis noktaları arası engel ışını, binek, kayıt), `CreatureCompanionCommands.Whales` (rezervasyon tablosu, hedef seçimi, bekleme kuralı), filo/mağaza/yönetim ekranı satırları, kayıt doğrulaması (çakışan hedef reddi), `fleet.whales.N` ve `creatures.whale.add` geliştirici komutları, C03 build.

**Claude kararları.** (1) Dolu kazıcı, rezervasyon olmasa da boş yeri olan bir otomatik balina varsa `haulWaitSeconds` kadar bekler; yoksa C02 teslimi. (2) Katmanlı kazı: `DigArea` hücreleri işlenme sayısını tutar, talep en az işlenmiş ve en yakın hücreyi seçer; alanda kazıcı 3 yengeç vuruşu / 12 salyangoz adımı sonra hücreyi bırakır. Tek hücrede derinleşen çukur her vuruşta çok daha az kum veriyordu; bu düzeltme balinasız C02 filosunun kazı hızını da 1.840'tan 4.400 L/dk'ya çıkardı (10 kazıcı, 600 sn).

**Verimlilik (PlayMode, 10 Sv4 yengeç, 500 L test deposu, 600 sn).**

| Filo | Kazılan L/dk | Gemiye teslim L/dk | Kazıcıların kazıda geçirdiği süre | Teslim sayısı |
|---|---:|---:|---:|---:|
| Balinasız | 4.400 | 4.350 | %14,1 | 87 kazıcı teslimi |
| 2 Sv4 balina | 9.730 | 8.923 | %29,2 | 57 (balina + kazıcı) |

Balina kazıyı %121, gemiye teslimi %105 artırdı; kazıcıların kazıda geçirdiği süre iki katına çıktı. Kalan süre hücreler arası yürüyüş ve dönüşte geçiyor (katmanlı kazının bedeli).

| Kontrol | Sonuç |
|---|---|
| EditMode | 482/483 PASS (1 açık atlama) |
| PlayMode | 475/476: 469 batchmode + 5 `Cursor.lockState` pencereli PASS; `SwimPlayModeTests.NormalSwimReachesConfiguredCruiseSpeed` tam koşuda iki kez 2,69 / 3,0 m/s ile düştü, tek başına ve Coral Gardens fikstürüyle birlikte geçiyor (gerçek zamanlı 2 sn bekleyen zamanlamaya duyarlı mevcut test; yüzme koduna dokunulmadı), 1 açık atlama |
| Stres (PlayMode, 280 sn) | 10 kazıcı + 2 balina: ort. 1,72 ms, p99 3,3 ms; 25 + 4: 3,37 / 5,2; 50 + 8: 5,10 / 7,6 ms; kütle korunumu, tek ödeme, her koşuda balina teslimi PASS |
| Build | Windows x64 `Builds/ATL-C03/Balina_Tasima_Testi.cmd` PASS |
| Build performansı (1600×900, 20 sn) | Canlısız 490 FPS p99 3,1 ms · 10 kazıcı 402 / 4,4 · 10+2 balina 372 / 4,6 · 25 305 / 5,6 · 25+4 284 / 6,1 · 50 218 / 7,0 · 50+8 202 FPS, %1 low 119, p99 7,8 ms; 0 istisna |

Süreç: Codex Developer `developer-194dcf` (Blender, 1 tur), `developer-19e595` (oynanış, 3 tur); Codex Reviewer `reviewer-5b92a8` (8 bulgu) ve `reviewer-0f6661` (3 bulgu; biri Claude'un katmanlı kazı değişikliğinde, Claude düzeltti). Claude: derleme hatası (`using Atlantis.Persistence`), verimlilik testinin teslim sayacı ve kapasitesi, katmanlı kazı, bekleme kuralı.

Bilinen sorunlar: (1) Stres koşularında tek tük 70–190 ms kare (birleştirilmiş kayıt yazımı ve balina teslimi anı; p99 8 ms altında). (2) Balinanın oyun içi görünümü build'de ekran görüntüsüyle doğrulanmadı (yalnız Blender render ve ikon). (3) Kuyruk yüzgeci yandan ince görünüyor. (4) `SwimPlayModeTests` zamanlama duyarlılığı. (5) Fiyat, kapasite, hız ve bekleme süresi taslak.

### 36.1 | ATL-C03-R01: balina görsel ve lojistik revizyonu (13.12.2026)
Durum: kullanıcı görsel revizyonu kabul etti (14.12.2026), push edildi. Kaynak: kullanıcı geri bildirimi 13.12.2026.

**Ölçü referansları (Unity, Coral Gardens).** Oyuncu kapsülü 1,8 m; tekne 10,5 m boy, 3,5 m en; yengeç L5 4,3 m, salyangoz L5 4,0 m. Önceki balina L5 7,9 m en × 8,2 m boy (yüzgeç açıklığı boyla eşit, ay balığı görünümü). Yeni hedef boylar: Sv 1 ≈ 3 m (oyuncunun ~1,7 katı), Sv 2 ≈ 5 m (yengeç L5'ten uzun), Sv 3 ≈ 8 m (teknenin ~0,8'i), Sv 4 ≈ 14 m (teknenin ~1,3 katı), Sv 5 ≈ 23 m (teknenin ~2,2 katı, oyuncunun ~13 katı). Yüzgeç açıklığı boyun en çok %45'i, gövde yüksekliği ~%20'si.

**Model.** Kambur ve mavi balina anatomisinden esinli, özgün, sevimli, low poly: uzun yatay gövde, belirgin kuyruk sapı, geniş yatay kuyruk yüzgeci, uzun göğüs yüzgeçleri, gövdeye orantılı kafa, gerçek balinaya benzeyen ağız çizgisi ve karın olukları. `BellyFull` etkisi siluet bozmayacak kadar azaltılır. Rig, soket ve klip adları korunur (Unity kurulumu ve kod aynı adları kullanır).

**Animasyon.** Kuyruk yukarı-aşağı (dikey) vuruşu ve gövde boyunca yumuşak dalga; ağır, akıcı dönüş; beklerken yüzgeçlerde hafif hareket; belirgin ağız açılan `Collect`; ondan farklı, anlaşılır `Deliver`.

**Görsel anlatım.** Toplama: balina kazıcıya yüzer, toplama konumunda durur, başını kazıcıya çevirir, ağzını açar; kum parçacıkları kazıcıdan ağza akar; parçacık miktarı ve animasyon gerçek aktarım adımlarıyla eşzamanlıdır; kazıcı doluluğu azalır, balinanınki artar; bitince ağız kapanır ve yeni hedefe döner. Teslim: kabuğa yüzer, kum balinadan kabuğa akar, para bildirimi gerçek ödeme anında gösterilir. Aktarım yoksa efekt yoktur; efekt kum veya para üretmez. İsteğe bağlı, sade durum etiketi (Kum toplamaya gidiyor / Kum topluyor / Teslimata gidiyor / Kum teslim ediyor / Bekliyor) ve doluluk çubuğu. İlk balina satın alımında kısa öğretici.

**Doğrulama.** Blender: beş seviyenin ön/yan/üç çeyrek renderı. Unity (build, oyun kamerası): ölçek karşılaştırması (oyuncu, yengeç, salyangoz, tekne, balinalar), toplama aşamaları, teslim, Sv 5 binme. Büyük balinanın dönüş, çarpışma, kamera ve binek kontrolleri yeni boylarla test edilir; performans C03 build'iyle karşılaştırılır; aralıklı yüzme testi ayrıca izlenir.



**R01 uygulama.** Model: `build_whale.py` yeniden (kambur/mavi balina esinli, uzun gövde, kuyruk sapı, yatay kuyruk yüzgeci, süpürülmüş göğüs yüzgeçleri, ağız çizgisi, boğaz olukları, soluk deliği), L1–L5 3/5/8/14/23 m, 9.040–9.488 üçgen, `BellyFull` gövde yüksekliğinin %5,5'i, `Collect` açık tutma k.12–29, `Deliver` bırakma k.21–29. Oynanış: boylara göre `Growth_Whale` verisi (`UpdateWhaleGrowthSizes`, Sv 4/5 hız 10/11 m/s taslak), ağız-önde servis pozu ve açık çene dahil gövde taraması, uzun yolculukta yüzeye yakın seyir ve hedefe yakın iniş, engelde alternatif yön/derinlik ve kurtarılabilir bekleme, gerçek aktarımla eşzamanlı kum akışı (aktarım başına en çok 128 parçacık) ve ödeme anında `+para` (üst üste binmeyen), durum etiketi ve doluluk çubuğu (G'den açılıp kapanır), ilk balina rehberi (kayıtta bekleyen/görüldü), Sv 5 binek kamerası ve geri vites, yüksek kare hızında dönüş, teslim kabuğu ve kum tümseği için build'de var olan URP malzemesi (önce magenta görünüyordu), dev çekim senaryosu (`-atlantisWhaleCapture`, 13 PNG). Codex: developer-78762a (Blender), developer-d38ab3 (4 tur), developer-b1df20 (1 tur + kredi bitti); reviewer-78610f. Son dört test hatasını Claude düzeltti (test kurulumları: çekim öncesi nişan nedeniyle kamera dönüşü, su sütunu dışı başlangıç noktaları, dar geçidin taban/tavanı, kazı aleti döngüsü kontrolü).

| Kontrol | Sonuç |
|---|---|
| EditMode | 482/483 PASS (1 açık atlama) |
| PlayMode | 482/483: 477 batchmode + 5 `Cursor.lockState` pencereli PASS, 1 açık atlama |
| Verimlilik (10 kazıcı, 600 sn) | Balinasız 4.400 L/dk kazı, 4.350 teslim · 2 balina 8.729 kazı (+%98), 8.212 teslim (+%89) |
| Stres (PlayMode, 280 sn) | 10+2: ort. 2,30 / p99 4,42 ms · 25+4: 4,08 / 6,45 · 50+8: 5,56 / 8,74 ms (C03: 5,10 / 7,64) |
| Build | `Builds/ATL-C03/Balina_Tasima_Testi.cmd` PASS; 13 oyun içi görüntü `Builds/Reports/C03-R01` |
| Build performansı | Makine yükü yüksekti (Chrome/ChatGPT), iki koşu arası sapma büyük: 50 kazıcı + 8 balina 177–236 FPS, p99 7,9–9,9 ms; C03 build 202 FPS p99 7,8 ms. Güvenilir karşılaştırma PlayMode stres sonuçlarıdır. |

Bilinen sorunlar: build performans ölçümü gürültülü; yüzme hız testi tam koşuda aralıklı (bu turda geçti); oyun kolu sağ çubuk ile alet döngüsü yeni rehber testinde doğrulanamadı (klavye R'nin de bu test kurulumunda döngü yapmadığı görüldü; rehberin basışı tükettiği doğrulandı).

## 37 | ATL-C04: gemi gelişimi ve filo kapasitesi (13.12.2026)
Durum: kullanıcı manuel kabul verdi (14.12.2026), push edildi. Kaynak: kullanıcı görevi 13.12.2026, GDD §05.

**Veri.** Yeni `ShipGrowthDefinition` (ScriptableObject): beş seviye; her seviyede ad, fiyat, filo kapasitesi, prefab, ikon. Taslak: Sv 1 Küçük Tekne (başlangıç, 3), Sv 2 Balıkçı Teknesi (8), Sv 3 Araştırma Gemisi (16), Sv 4 Okyanus Gemisi (32), Sv 5 Atlantis Sefer Gemisi (64). Fiyatlar taslak ve veride. Gemi seviyesi `OperationEconomy` seviye kaydında (`ship.expedition`, kayıt doğrulamasında bilinen kimlik); satın alma mevcut atomik `TryPurchase` ile, tek ücret.

**Kapasite.** `CreatureCompanionCommands.FleetCapacity` gemi seviyesinin kapasitesini, `FleetCount` sahip olunan bütün canlıları sayar (ana yengeç, satın alınmışsa ana salyangoz, ek kazıcılar, balinalar). Mağazada yeni canlı getiren her alım (ek kazıcı, balina, yeni türün sahipliği) sayım ≥ kapasite ise para alınmadan reddedilir (`EconomyResult.CapacityFull`): "Filo kapasitesi dolu (N/M) · Gemiyi yükselt"; satır "Kapasite dolu" gösterir. Yerleştirme (`CompanionCapacity`) sınırsız kalır; seviye geliştirme, komutlar ve mevcut canlılar kapasiteden etkilenmez. Eski kayıtta sayım kapasiteyi aşarsa hiçbir canlı silinmez; yalnız alım kapalıdır. Geliştirici komutları (stres, yakalama) kapasiteyi atlar.

**Görsel ve sahne.** Beş gemi modeli Blender betiğiyle (`Art/Ships/Source/build_ship.py`): low poly, cozy, mevcut gemi ve sanat yönüyle uyumlu; seviyeler gövde ve güverte düzeniyle değişir. Ölçü referansı: mevcut tekne 10,5 m; balina Sv 5 23 m; oyuncu 1,8 m. Taslak boylar Sv 1 ≈ 8 m, Sv 2 ≈ 11 m, Sv 3 ≈ 17 m, Sv 4 ≈ 26 m, Sv 5 ≈ 38 m. Mevcut operasyon platformu (y −2,2 m, mağaza, kum teslim noktası, oksijen) ve teslim kabuğu konumları değişmez: bütün gövdeler platformun üstünde kalır (omurga ≥ y −1,6 m) ve etkileşim noktalarını kapatmaz. Çalışma anında `ShipGrowthVisual` (BoatSedimentProcessor'a eklenir) yazılmış "Salvage Boat" görselini gizler ve seviyenin modelini aynı konum ve yönde, çarpıştırıcısız gösterir; ekonomi değişince modeli değiştirir; sahne dosyası değişmez. Modeller FBX'in kök dönüşünü (eksen dönüşümü) korur. Yükseltmede oyuncu yeni gövdenin sınırları içindeyse ve platform boşluğunda (5,92 × 5,12 m, su altı) değilse tekne kontrol noktasına (Boat Refill RespawnPoint) taşınır. Editör: Atlantis > Setup Ships (veri ve prefab bağı), Atlantis > Bake Ship Icons. Devam eden teslimler, kazı alanları ve balina rotaları gemi kimliğine değil, değişmeyen teslim noktasına bağlı olduğu için etkilenmez.

**Arayüz.** Mağaza (mevcut BoatTerminal): gemi satırı (mevcut seviye, sıradaki gemi, yeni kapasite, fiyat, ikon). Yönetim ekranı (G) üst satırı: gemi adı ve seviyesi, canlı sayısı / kapasite. Yeni menü yok.

**Kayıt ve test.** Kayıt şeması değişmez (7); gemi seviyesi ekonomi seviyesi olarak saklanır, eski kayıtlarda Sv 1. Geliştirici: F10 > Ekonomi > Gemi Sv 1–5 (`ship.level.N`), `-atlantisShipCapture -atlantisCapture <dizin> marks` ile oyun içi görüntüler. Testler: kapasite sınırı ve bildirimi, tek ücret, yükseltmede canlı/depo/görev/balina rotası korunumu, oyuncunun güvenli yeri, aşan eski filo, kayıt/yükleme, 64 canlı stres, mevcut regresyon, aralıklı yüzme testi takibi.

**Sonuç (14.12.2026).** Testler: EditMode 484/484 (+1 atlandı), PlayMode 481/487 (+1 atlandı); 5 başarısız test bilinen batchmode `Cursor.lockState` testleri, pencereli koşuda 5/5 geçti. Yüzme hız testi bu tam koşuda geçti. Yeni: `ShipGrowthTests` (veri, tek ücret, kayıt), `CoralGardensPlayModeTests.Ships` (kapasite/bildirim/tek ücret, eski fazla filo ve kayıt/yükleme, gövde içi oyuncu taşıma, 64 canlı koşusunun ortasında Sv5'e yükseltme: canlı durumları birebir aynı, teslim sürüyor, kum ve para korunuyor). PlayMode 55 kazıcı + 8 balina (64): ort. 8,4 ms, p99 13,7 ms. Build (1600×900, 20 s, Sv5): 0 canlı 458 FPS; 10+2 400; 25+4 344; 50+8 206; 54+8 (+yengeç, salyangoz = 64) 198 FPS, p99 8,6 ms; istisna yok. Görsel: Blender karşılaştırma görüntüleri `Art/Ships/Renders`, oyun içi 15 görüntü `-atlantisShipCapture`. İnceleme: Codex kredisi yok; inceleme ve doğrulama Claude tarafından.

Bilinen sorunlar: Sv5 mağaza görüntüsünde kamera terminal gövdesine yakın; Sv 1 teknesi platformdan dar olduğu için platform kenarları görünür; build performansı makine yüküne göre gürültülü; fiyatlar taslak.

## 38 | ATL-C05-A: Ahtapot ve Istakoz (14.12.2026)
Durum: kullanıcı manuel kabul verdi (15.12.2026), push edildi. Kaynak: kullanıcı görevi ATL-C05-A, GDD §04.

**Kimlik ve veri.** `creature.octopus` ve `creature.lobster` birer `Digger` büyüme tanımıdır (`Growth_Octopus.asset`, `Growth_Lobster.asset`); her birinin kendi sahiplik yükseltmesi vardır (eski kayıtlarda kilitli). İlk alım Sv 1 ana canlıyı açar; ek kopyalar Sv 4 başlar ve ayrı gelişir; hepsi gemi kapasitesine sayılır (§37). Canlı seçimi tür kimliğiyle yapılır; `Shovel` → yengeç, `Vacuum` → salyangoz eski kimlikleri korunur. `CreatureGrowthLevel` iki alan kazandı: `digPoints` (vuruş başına eş zamanlı temas; varsayılan 1) ve `digReach` (temas yerleşimi ve alan rezervasyon menzili). Ahtapot temasları 1/2/4/4/8, ıstakoz 1/1/2/2/2. Fiyat, güç, genişlik, hız, yürüyüş, vuruş aralığı ve depo veridedir (taslak): ahtapot sahiplik 8.000 / kopya 9.000, Sv 2–5 3.000/5.000/8.000/18.000; ıstakoz 9.000 / 10.000, 3.500/6.000/9.000/20.000; ıstakoz gücü yengecin 2 katı, genişliği 1,4 katı, el hızı 0,65–0,72, Sv 4/5 yürüyüş 2,6/3,2 m/sn (yengeç 3,6/4,5).

**Kazı.** El, saha ve binek aynı `CreatureDigStroke` yolunu kullanır: temaslar sıralı olarak mevcut `ExcavationSite.Dig` ile işlenir, her temas güncellenmiş ızgarayı okur (kütle bir kez sayılır); engelli temas diğerlerini durdurmaz; depo dolunca vuruş durur. Binekte her temas kendi kazı alanını bulur. Taşınabilir bir collider'ın kapattığı temas `Obstructed` işaretlenir; hücre bitmiş sayılmaz, 6 s sonra yeniden denenir (`DigArea.RetryAt`).

**Rezervasyon.** `DigArea.ClaimGroup` bir ankraj ve erişimdeki boş komşuları ayırır; başka canlının veya aynı canlının diğer kolunun hücresi asla dönmez; kenarda kısmi grup olur. Bütün hücreler geri çağırma, alma, yeniden görev, binme, kapatma, alan askıya alma, yok olma, yükleme ve balina beklemesinde bırakılır. Balina bir canlıdan kum alırken o canlı yerinde kalır ve yeni hücre ayırmaz.

**Sunum.** `Tool_Octopus*`/`Tool_Lobster*` prefabları (Setup Creature Growth / `SetupContactDiggers`), L4/L5 LODGroup, L5 Seat ve gövdeyi kapsayan biniş kutusu. Animasyon gerçek temas sayısına göre seçilir (DigStrike/DigHold, MultiDig2/4/8, DualDig) ve vuruş, README'deki temas karesinde işlenir; geç karede temas pozu gösterilir. Kum efekti her gerçek temas noktasında; balina aktarımında `Transfer` ve `MouthTip`. İkonlar `BakeContactDiggers`. Geliştirici: `fleet.mixed.N`, `-atlantisDiggerCapture`.

**Kayıt.** Şema 7 değişmez; tür, kopya, seviye, depo ve görev mevcut alanlarla saklanır; rezervasyonlar geçicidir.

**Sonuç (15.12.2026).** Testler: EditMode 489/489 (+1 atlandı); PlayMode 497/503 (+1 atlandı), 5 başarısız test bilinen batchmode `Cursor.lockState` testleri, pencereli koşuda 5/5 geçti. Yeni: satın alma + kapasite + tek ücret, elde 1/2/4 temas ve kütle korunumu, engelli kol, kol başına benzersiz rezervasyon ve tek ödemeli teslim, engelli hücrenin yeniden denenmesi, balina aktarımı (ahtapot ve ıstakoz; dolu kazıcı aktarım boyunca yerinde), Sv 5 binek kazısı ve iniş, kayıt/yükleme, karma filo stresi 10/25/50/64.

Verim (PlayMode, Sv 4, 3 kazıcı, 8 × 8 m alan, 240 s; taslak veri; L/dk kazılan / teslim): yengeç 4.898 / 3.000, +1 balina 5.510 / 2.566; salyangoz 9.233 / 5.400, +1 balina 19.693 / 15.602; ahtapot 11.349 / 6.750, +1 balina 14.989 / 12.125; ıstakoz 13.313 / 7.500, +1 balina 13.952 / 8.210. Hiçbir alan 240 s içinde tamamlanmadı. Ahtapot ve ıstakoz yengeçten 2,3–2,7 kat fazla kazıyor; ıstakozun düşük vuruş hızı tek balinanın etkisini sınırlıyor.

Performans: karma filo PlayMode (editör) 64 canlı ort. 6,7 ms, p99 10,1 ms; kare başına GC medyanı 7,4 KB; 15–65 MB'lık kareler yalnız mevcut kayıt yolunda (her sıçrama bir kayıtla çakışıyor, kayıt dışı sıçrama 0). Build (1600×900, Sv 5 gemi, `fleet.mixed.N`): 0 canlı 343 FPS, 10 → 224, 25 → 177, 50 → 124, 64 → 119 FPS (p99 19,7 ms, %1 düşük 35 FPS); makine yükü önceki ölçümlerden yüksek (C04'te 0 canlı 458 FPS). CPU/GPU ayrımı ölçülmedi (Frame Timing Stats kapalı).

İnceleme: Codex Developer (sanat ve oyun), Codex Reviewer; Codex 3. düzeltme turunda kredisi bitti, inceleme düzeltmelerini Claude tamamladı. Oyun içi görüntüler `-atlantisDiggerCapture` (Builds/Reports/C05-A).

Bilinen sorunlar: saha ve binekte kol uçları rezerve hücrelere IK ile eşlenmez (hücreler kol erişimi içinde seçilir); ahtapot Sv 1–3 ve L4 öncesi biçim farkı küçük; ıstakoz L5 anteni kıskacın önünden geçebilir; elde nişan her karede çift ön izleme yapar (inceleme maddesi 7, yapılmadı); 64 canlıda build p99 ~20 ms; fiyatlar taslak.

### 38.1 | ATL-C05-A-R01: animasyon ve dokunaç revizyonu (15.12.2026)
Durum: kullanıcı manuel kabul verdi (15.12.2026), push edildi. Kaynak: kullanıcı görsel geri bildirimi (animasyonlar eksik, ahtapot kolları kötü).

**Sanat.** Ahtapot kolları yeniden kuruldu: kol başına 10 deform kemiği (önce 5), 41–61 halka (önce 21–26), 2–3 komşu kemiğe ikinci derece B-spline ağırlık; kol boyunca ilerleyen dalga, dipte küçük uçta büyük genlik, kollar arası faz farkı, uç gecikmesi. Istakozda sekiz bacaklı ağır yürüyüş (yere basan ayak kayması Sv 5'te 6,3 m'den 1,3 mm'ye), kıskaçla destekli kazı, anten/ağız/kuyruk/göz ikincil hareketleri. Yeni klipler: iki türde `Wait` (L1–L5), L4/L5'te `Turn`, `TurnRight`, `Carry`. Temas kareleri değişmedi. Önce/sonra ve klip önizlemeleri `Art/Creatures/Renders/<Tür>/R01_Compare`, `Clips`.

**Oyun.** Temaslı kazıcılarda tek `AnimationMixerPlayable` ile 0,2 s çapraz geçiş; klip saatleri korunur; kazı klibi temas karesinde tam ağırlıkta. Durum → klip: dinlenme `Idle`; emir bekleme, hücre bekleme, alan tamam/askıda, balina bekleme `Wait`; yürüme `Walk`, yüzme `Swim`, yerinde dönüş `Turn`/`TurnRight`; deposu en az yarı dolu görünür hareket (takip, emir, alan içi, binek) `Carry`; kazı `DigHold`/`MultiDig2/4/8`/`DualDig`; balina aktarımı `Transfer`. Kabuğa teslim ve dönüş yer altında kalır (tasarım). Yürüyüş temposu mesafeden (yaklaşık 0,8 çevrim/s; ıstakoz adımı veride). Saha/binek vuruş süresi klip uzunluğu (ahtapot 1,4/1,6 s, ıstakoz 1,8 s), güç orantılı ayarlandı. Elde ahtapota yengeç nişan düzeltmesi uygulanmaz. Aktarım iptali emirleri geciktirmez. Balina bekleme politikası veride (`waitForCurrentHaulRoundOnly`, ahtapotta açık; uygun balina yoksa en çok `haulWaitSeconds` bekler, sonra kendi teslimine çıkar).

**Sonuç.** EditMode 489/489 (+1 atlandı); PlayMode 511/517 (+1 atlandı), 5 başarısız bilinen batchmode imleç testi, pencerede 5/5. Verim (Sv 4, 3 kazıcı, L/dk kazılan): ahtapot 13.189, +balina 13.585; ıstakoz 13.192, +balina 14.367; yengeç 4.888 / 5.510; salyangoz 9.233 / 19.693. C03 yengeç+2 balina verimi 7.315 L/dk (balinasızın 1,64 katı; C03'te 1,98 kat, düşüş C05-A'daki "aktarımda yerinde kal" kuralından). Build (1600×900, Sv 5, `fleet.mixed.N`): 0 canlı 300 FPS, 64 canlı 197 FPS, p99 8,2 ms (makine yükü değişken). İnceleme: Codex Developer (sanat, oyun), Codex Reviewer (iki engelleyici bulgu düzeltildi).

Bilinen sorunlar: saha/binekte kol uçlarının hücreye IK eşlemesi yok; teslim yolculuğu yer altında olduğundan `Carry` yalnız görünür hareketlerde; yengeç+balina verim oranı test sınırına (1,6×) yakın; dönüş klipleri yerinde döner, hareket hâlinde dönüşte `Walk` sürer.

### 38.2 | Locomotion (R02)

Sv 4 ve Sv 5 temas rig’leri dururken `Idle`, emir veya hücre beklerken `Wait`, sıçrayışta `Swim` oynatır. Görünür hareket `Walk` ile `Run` arasında ölçülen yatay hıza göre yaklaşık 0,15 sn zaman sabitiyle karışır. İki klip kendi uzunluğunda aynı normalize fazı örnekler. Faz, alınan mesafenin karışım ağırlığıyla hesaplanan adım boyuna bölünmesiyle ilerler. Depo en az yarı doluyken `Carry` aynı fazı yürüyüş adımıyla ilerletir. Pozlar arasındaki çapraz geçiş 0,2 sn sürer.

Takip, geri çağırma ve alan içi rotalarda hız yaklaşık 0,35 sn içinde artar ve varış mesafesine göre frenlenir. 2,5 m içindeki alan hücrelerine giderken hızlanma 0,12 sn, dönüş 240°/sn kullanır. Gövde baktığı yönde ilerler. Yön hatası 55–90° aralığında yavaşlar, 90°’yi aştığında yerinde döner. Normal dönüş hızı klibin çevrim açısı ve süresinden hesaplanır ve 90–240°/sn aralığında tutulur. `Turn` ve `TurnRight` dönüş işaretine göre seçilir. Yerinde dönüş, ilerleme görülmeyen süreden en fazla 180°’lik bir dönüş kadar düşülür. Rota son süresi yerinde dönüş boyunca işlemeye devam eder. Saha kazısında vuruş hazırlığı gövde hedefin 5° yakınına döndüğünde başlar. Binek aynı klip karışımını ve dönüş pozlarını kullanır. Tam `Run` ağırlığına ulaşıldığında sprint oynatma hızını artırır. Teslim ve dönüş geçişleri yer altında kalır.

**ATL-C05-A-R02 doğrulama (15.12.2026).** Kök neden: ıstakozun `Walk` klibi 2,6 m/sn hızda yaklaşık 9 kat hızlı oynuyordu, ahtapotun adım boyu (4 m) ölçülmemişti, yön tek karede değişiyordu ve hızlanma yoktu. Blender'da Sv 4/5 için `Run` eklendi; `Walk`, `Carry`, `Turn` ve `TurnRight` yeniden yapıldı. Ölçülen adımlar `Art/Creatures/README.md` içinde, basma kayması ≤ 8 mm. Yeni PlayMode testleri (`CoralGardensPlayModeTests.Locomotion`) her iki tür için şunları kapsar: Idle→hareket→Idle, hareket→dönüş→hareket, alan içi yapay zekâ, binek, kayıt/yükleme, sürekli yön değiştiren geri çağırma, takip yakalaması ve arkadaki hedefe kazı. Sonuçlar: EditMode 489/489. PlayMode 527/533; kalan 5 vaka yalnız batchmode'da düşen imleç testleri ve pencereli modda 5/5 geçti. Kazılan L/dk (taban ±%10): ahtapot 12.478 / 12.774, ıstakoz 12.500 / 12.688 (balinasız / bir balina). Windows build içinde izole kayıtla oyun içi kayıtlar alındı: takip, dönüş, alan ve binek için kare başına durum CSV'si (`Builds/Reports/C05-A-R02`). Ajanlar: developer-08d421 (sanat), developer-2061f9 (oyun, 4 tur), reviewer-e0ae92 (2 tur).

Durum: kullanıcı manuel kabul verdi (15.12.2026), push edildi. Kaynak: kullanıcı geri bildirimi (yürüme/hareket animasyonları eksik).
