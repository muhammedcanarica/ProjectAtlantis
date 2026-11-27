# Project Atlantis | Technical Design Document
**v1.0 · 27 Kasım 2026 · Unity 6000.3.9f1 · C# · URP**

Durum: GDD v1.0'a bağlı hedef mimari ve geçiş planı. Yeni özellikler uygulanmış veya test edilmiş değildir. Teknik öneriler prototip sonuçlarına göre değişebilir. Takvim/süre sınırı yok. Mevcut Unity projesi korunur.

## 01 | Başlangıç durumu ve kaynaklar
Referanslar: `docs/GDD_Kurtarma.md` (P6), `docs/TDD.md` (§14–18 dahil, GitHub main), `docs/GorselStil.md` (V01), kullanıcı tarafından paylaşılan V02 raporu ve manuel kabul. GitHub'daki TDD V01 sonuna kadar okunabildi; V02 yerel kodu bu çalışma kapsamında incelenmedi. Yerel HEAD son raporda `84007d9`, V02 push edilmemişti; güncel Git durumu D00'da tekrar kontrol edilir.

| Önceki aşama | Raporlanan doğrulama |
|---|---|
| P6 | EditMode 228/228, PlayMode 146/146, build/smoke PASS. |
| V01 | EditMode 228/228, PlayMode 147/147, build/smoke PASS. |
| V02 | EditMode 228/228, PlayMode 150/150, build/smoke PASS; kullanıcı manuel 8/8 PASS. |
| Ağ | Gerçek multiplayer NOT_RUN. |

V02 kullanıcı değerlendirmesi: ganimet/model 4/5, tekne 4/5, istasyon/HUD 3/5, batık/kalıntı/ekipman/efekt/canlılık/devam isteği 3/5. V01'e göre istasyon ve HUD 5→3, tekne 5→4, batık 2→3, kalıntı 1→3. V02 başlangıçta 4,2–4,4 sn takılma raporlandı; sebebi doğrulanmadı. Bu sonuçlar yeni kazı sistemine aktarılmış testler değildir.

## 02 | Mevcut sistemlerin geçişi
| Sistem / mevcut bileşen | Önerilen işlem |
|---|---|
| Player, yüzme, Input System | Koru; yeni alet/araç modları ve gemi ikmaline uyarla. |
| Oksijen, sağlık, basınç | Koru; ölüm kesintisi ve mağaza tabanlı derinlik ilerlemesi. |
| SalvageWorld / SalvageAuthority | Koru, kazıyla görünürlük ve fiziksel bağlantılarını genişlet. |
| OperationEconomy | Koru; eleme, sipariş, ikinci el, gemi/araç alımı, ölüm kesintisi. |
| ExpeditionState / PointOfInterest | Koru; zorunlu ipucu zinciri yerine bölge/operasyon hedefleri. |
| BuriedSalvage | Yığın başına E hamlesinden gerçek kazı durumuna adaptör; D01 kabulüne kadar silme. |
| DiverInstruments | Koru; yeni gömülü hedefler ve tortu yüzeyi ile bağla. |
| SaveManager / SaveData | Koru; sürümlü kazı, gemi, araç ve otomasyon verileri ekle. |
| Creature sistemi | Mevcut manta/köpek balığı kodunu doğrula ve genişlet. |
| Crafting / kamp bankası | Yeni ana döngüden kaldır/uyarla; eski kayıtlar için uyumluluğu koru. |
| VisualModels / ModelKit | Low Poly üretim hattını koru; okunabilirlik ve collider testi. |
| OperationGoals / HUD | Kısa bağlamsal öğretici ve yeni operasyon hedeflerine dönüştür. |

D00'da gerçek dosya, asmdef, sahne ve test envanteri çıkarılır; yukarıdaki adlar mevcut dokümandan alınmıştır, güncel kod konumları garanti edilmez. Eski sahneler ve kayıtlar geçiş kanıtı alınmadan silinmez. V02 kabul edilen commitleri kontrol et, kullanıcı çalışmasını koru; push/merge işlemleri açık görev kapsamına göre yapılır.

## 03 | Mimari ve veri otoritesi
Tek Unity projesi, özellik bazlı modüller, KISS. Mevcut `Assets/Atlantis` yapısı ve asmdef bağımlılıkları incelenerek uyarlanır; tüm projeyi yeniden yazma yok. Önerilen yeni özellikler: Excavation, Processing, Vehicles, Automation; mevcut Core, Player, Exploration, Creatures, Inventory, Persistence, Presentation kullanılır. Yeni asmdef sadece bağımlılık sınırı gerektiriyorsa.

Akış: Input/UI → komut → yerel otorite → doğrulama → değişen durum → olay/sonuç → görsel temsil ve kayıt. D11'de aynı komutlar host otoritesine bağlanır. UI veya VFX kendi başına para, stok ya da keşif durumu değiştirmez. ScriptableObject tanımları salt okunur; runtime state ayrı tutulur. Kalıcı içerik ID'leri sahne adından ve network ID'den bağımsızdır.

| Önerilen veri | Sorumluluk |
|---|---|
| ExcavationRegionDefinition | Sınır, başlangıç yüzeyi, taban, zemin tipi, yenilenebilir alt alanlar. |
| ExcavationState | Değişmiş hücre/chunk verileri, stok, sürüm/revizyon. |
| SedimentBatch / MaterialDefinition | Kaynak alanı, miktar, içerik seed'i, işleme durumu, fiyat. |
| Equipment / Ship / VehicleDefinition | Fiyat, kapasite, işlev, uyumluluk, görsel prefab. |
| OperationState | Bölge, hedefler, kalıcı keşifler, final bayrağı. |
| MachineState / ConnectionState | Makine kimliği, konum, port, tampon, iş alanı. |

Önerilen isimler yeni API sözleşmesi değildir; mevcut sınıflara uyum D00'da belirlenir. Para ve adetler tamsayı, tortu kütlesi sabit ölçekli tamsayı (örn. gram) olarak önerilir; fizik koordinatları float. Her işlem başarısız olduğunda yan etkisiz kalmalı.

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

## 05 | Tortu, eleme ve ekonomi
Kazıdan kabul edilen tortu, envanterde yığın/parti olarak tutulur. Parti seed'i ve kaynak bölgesi içeriği belirler; yeniden yükleme veya eleme UI'ını açma sonucu yeniden rastgeleleştirmez. D02'de miktara orantılı, seed ile tekrarlanabilir sonuç; minimum gelir garantisi prototipte dengelenir. Bir partiyi bölmek, birleştirmek veya yarım elemek toplam ödülü çoğaltamaz. Büyük eşya ayrı dünya ID'sine sahiptir.

Eleme akışı: rezervasyon → kısa manuel girdi veya otomatik makine tick'i → girişten düş → sonuçları çıkış tamponuna ekle → tamamlanan miktarı kaydet. Çıkış doluysa bekle; iptal ve reload işlenmiş girdiyi yeniden ödüllendirmez. Manuel ve otomatik aynı kuralları çağırır. Kullanılabilir küçük mineral envantere/depo kargosuna gelir; tortu kendi başına satış geliri değildir.

Ekonomi atomik komutlar: Deliver, Sell, FulfillOrder, PurchaseEquipment, PurchaseShip, Resell, ApplyDeathFee. Teslim ≠ satış korunur. Ortak bakiye negatif olamaz; her satış/kurtarma benzersiz ID ile tekilleştirilir. Sipariş opsiyonel, aynı yük hem normal satış hem sipariş ödülü alamaz. Fiyat ve kapasite data asset; hiçbir değer kod içinde çoğaltılmaz.

Satın alınan eşya fiziksel kullanım/rezervasyon durumunu tutar; ikinci el satış aktif veya gerekli bağlantısı olan aracı güvenli biçimde reddeder. Ücretsiz temel set korunur. Gemi satın alma ve eski gemiden eşya aktarımı aynı otorite işlemiyle gerçekleşir; dolu depo, kurulu makine ve kullanımda araç varsa güvenli geçiş veya açık red gerekir. Denge testinde tüm zorunlu erişim yolları şansa bağlı olmamalı; oyuncu parasız kalırsa temel gelir elde edebilmeli.

## 06 | Kurtarma, araçlar ve navigasyon
Mevcut SalvageAuthority durumlarını koruyarak yeni bağlantılar ekle: gömülü → erişilebilir → bağlı/taşınan → teslim → satıldı. Ağırlık, net kaldırma kapasitesi ve bağlantı uyumu doğrulanır. Küçük yük tek basit etkileşim; ağır yükte sabit bağlantı soketleri seçilir. İlk vinç deneyi fiziksel halat görseli + kontrollü kaldırma kısıtı; karmaşık çoklu joint ağı yalnız gerekirse. Nesne sahipliği tek yerde; ayrılma/ölüm rezervasyonu temizler.

Batık için RecoveryMode (whole/parts) ve kalıcı parça ID'leri. İlk geri dönüşü olmayan parça çıkarma işlemi bütün kurtarma seçeneğini kapatabilir; UI önceden uyarır (teknik öneri). Bütün batık ve parçaları birlikte satılamaz. Büyük gövdeler için kontrollü hareket/çarpışma modeli; gerçekçi gemi hidrodinamiği zorunlu değil. Solo kullanım için sıra ile bağlama ve uzaktan vinç kontrolü mümkün olmalı.

Araç durum makinesi: Idle → Reserved → Mounted/RemoteControlled → Working → Released/Recovery. Sürülebilir araçta oyuncu girdi yetkisi araca yönlendirilir; uzaktan araçta beden güvenli konumda kalır. Ayrılma, ölüm, çıkış ve yüklemede kontrol temizlenir. Araçlar gerçek kazı otoritesini kullanır; ayrı ödül algoritması yok.

Navigasyon: dünya haritasında bilinen hedef seçilir → erişim şartı ve gemi/oyuncu durumu kontrol edilir → operasyon konumu güvenli biçimde değişir. D05'e kadar mevcut sahnede konum taşıma; harita büyüyünce profil ölçümüne göre additive sahne/streaming. Başka bölgedeki kalıcı durum korunur. Oyuncu su altındayken veya yük asılıyken seyahati engelleme, co-op hazır onayı ve makine işinin duraklatılması öneridir; kesin UX test edilir.

## 07 | Canlılar, otomasyon ve tehlikeler
Mevcut CreatureDefinition, yetenek bileşenleri, bağ ve mini oyun otoritesi incelenir. Tür başına davranış: manta binek, köpek balığı tarama; diğer türler ihtiyaç oldukça eklenir. Mini oyun başarı/iptal/bağlantı kopması rezervasyonları doğru çözer. Canlı görevleri gerçek dünya nesneleri/kapasitesi üzerinden çalışır; ganimet çoğaltmaz. Basit waypoint + engel sorgusu; 3B pathfinding ancak testler gerektirirse.

Tehlikeler okunaklı uyarı, kaçınma ve uzaklaştırıcı ekipmanla ele alınır. Ölüm işlemi bir kez ortak bakiyeden sınırlı kesinti, güvenli dönüş ve rezervasyon çözme; kritik ekipman ve keşifler korunur. Öneri: ölümde eldeki yük güvenli konuma bırakılır, envanter ek ceza olarak silinmez. Kesinti tutarı TBD.

Otomasyon grafiği: makine ID + giriş/çıkış portu + bağlantı ID. İlk sürüm yönlü, çevrimsiz ağ; port uyumu, mesafe, kapasite ve bölge sınırı doğrulanır. Boru görseli otorite durumunu gösterir. Sabit, düşük frekanslı simülasyon tick'i; tampon doluysa bekleme/backpressure. Malzeme korunumu: kazıcıdan ayırıcıya aynı miktar aktarılır, kapasite aşılmaz. Otomatik kazıcı oyuncuyla aynı kazı komutunu çağırır.

Özel yapı ile karşılaşıldığında ilgili iş durur, oyuncuya konum bildirimi verilir. Yenilenebilir kaynaklar kontrollü; kapalı oyunda üretim yok. D08'de önce bir kazıcı, bir ayırıcı, bir gemi zinciri; çoklu hat ve robot ancak tek hat doğrulanınca. Makine başına per-frame Update ve fiziksel kum tanesi GameObject'i kullanma. Gemi değiştirirken bağlantılar ve tamponlar saklanır veya kullanıcıya açık güvenli söküm uygulanır.

## 08 | Kalıcı dünya, kayıt ve geçiş
Mevcut Persistence/SaveManager atomik yazım altyapısını koru. Yeni schemaVersion kararı gerçek dosya formatı incelendikten sonra alınır; mevcut şema 2 için eski kayıt migration testi. Yeni kayıt alanları: worldId/contentVersion, worldClock, operation/balance/cargo, player states, ownedEquipment/ships, vehicles, creature states, excavation chunk revizyonları, sediment batches, processing buffers, salvage states/connection sockets, machines/ports, region progress, final flag.

Başlangıç yüzeyi sabit içerik tanımından gelir; yalnız değişen chunk verisi (delta veya quantized örnekler) kaydedilir. Chunk kimliği ve çözünürlüğü sürümlenir. İçerik değişince eski kazı deltasını körlemesine uygulama; açık migration veya korunmuş eski kayıt kullan. Yenilenebilir alanın nesli ve kalan süresi kaydedilir. Büyük keşifler ve final tekil kalır. Kayıt boyutu, yükleme süresi ve çok sayıda chunk değişimi ölçülür.

Snapshot tek otorite durumundan alınır; temporary file → doğrulama → atomik replace → backup. Bozuk asıl kayıt backup ile denenir; ikisi de geçersizse üzerine yazılmaz. Gerçek kullanıcı save'i üzerinde otomatik test yapılmaz. Reload sırasında sürüş/mini oyun rezervasyonları çözülür, asılı yük ve tampon malzemesi tutarlı korunur. Fiyat değişimi mevcut satın alma geçmişini geriye dönük değiştirmez.

Eski P6/V02 dünyası geçişi: önce kopya kayıtla fixture test; mevcut bakiye, ekipman ve satılmış ganimetleri koru. Eski crafting'den gelen derinlik/çanta bonuslarını geçişte geriletme; yeni satın alma sistemiyle uyumlu temsil oluştur. Eski yığın kazısı/ipuçları yeni zemin/operasyon durumuna bire bir eşlenemiyorsa açık uyumluluk politikası oluştur; eski dosya korunur. Sessiz sıfırlama yok.

## 09 | Multiplayer, performans ve sunum
D11'e kadar gerçek ağ paketi eklenmez. Yerel tek yazıcı sözleşmesi ve test edilebilir komutlar korunur. Daha sonra NGO + Unity Transport adaydır; kurulu Unity ile güncel uyumu, Steam oturum/relay ve lisans koşulları D11'de doğrulanır. Host ortak para, kaynak, zemin, yük, araç ve final durumunun otoritesidir. Kalıcı oyuncu ID'si bağlantı clientId'sinden bağımsız.

Geç katılım: içerik sürümü doğrula → dünya snapshot (chunk değişimleri, ekonomi, makine, keşif) → revizyon sıralı delta → kontrolü aç. Kazı için her vertex/her frame mesaj değil, otoritece doğrulanan değişen chunk delta'sı ve gerektiğinde snapshot. Client tekrar isteklerinde requestId sonucu tekilleştirilir. Sürüş ve yük konumu snapshot/interpolasyon; görseller yerelde üretilir. Bağlantı kopmasında aktif araç, halat ve canlı rezervasyonu çözülür; host ayrılırsa güvenli oturum kapanışı, host migration kapsam dışı. 2 ve 4 oyuncu testleri olmadan ağ PASS denmez.

Low Poly URP, mevcut ModelKit ve VisualModels ile prefab üretimi; basit collider, siluet ve malzeme ayrımı. VFX/audio yalnız onaylanan olaylardan. HUD bağlamsal; 720p/1080p ve farklı en-boy oranlarında kontrol. Gemi satış/mağaza/ikmal işaretleri okunur olmalı. İlk modelleme hedefi kazı hissi, sonra içerik. TR/EN ve yayın donanım hedefi henüz kesin değil.

Öneri performans kapısı: mevcut cihazda 1080p için 60 FPS ve tutarlı frame time hedefle; minimum donanım iddiası yok. D01/D03 ve D08'de ortalama FPS, %1 low, CPU/GPU frame time, GC allocation, collider/mesh rebuild süresi, draw call, açılış ve save boyutunu aynı koşullarda ölç. V02 açılış takılmasını profil kanıtıyla incele, shader olduğunu varsayma. Chunk, makine ve aktif canlı sayısı ölçümle sınırlandırılır.

## 10 | Geliştirme sırası ve kabul kapıları
| İş | Çıkış ölçütü |
|---|---|
| D00 Doküman / analiz | Güncel kod, Git, test, save şeması ve çelişkiler doğrulanır; koru/uyarla planı. |
| D01 Fiziksel kazı | Kürek/vakum, gerçek zemin ve collider, kütle korunumu, kalıcılık. |
| D02 Tortu ekonomisi | Envanter, kısa eleme, sabit seed, satış, çift ödül yok. |
| D03 Oynanabilir döngü | İlk tekne/bölge, hazine, satış, en az bir yeni işlev açan satın alma. Kullanıcı eğlence testi. |
| D04 Kurtarma | Basit ve çoklu bağlantı, parça/bütün seçimi, solo mümkün. |
| D05 Dünya | Harita navigasyonu, doğal/basınç engelleri, kalıcı ve yenilenen alanlar. |
| D06 Gemi / makineler | Satın alma/ikinci el, sürüş/uzaktan kontrol, kapasite ve yükleme. |
| D07 Canlılar | Mini oyun, yardımcı ve tehlikeli davranış, güvenli dönüş. |
| D08 Otomasyon | Port bağlantısı, tek hat, gerçek stok, durma/bildirim, reload. |
| D09 Final | Operasyon hedefleri ve sarayın fiziksel açılması; bitiş tek sefer. |
| D10 Görsel / ses | Low Poly bütünlük, okunabilirlik, efekt ve performans ölçümü. |
| D11 Co-op | 2 ve 4 gerçek oyuncu, ortak bakiye/dünya, geç katılım/kopma. |
| D12 Yayın kabulü | Baştan sona solo/co-op, denge, kayıt ve performans. |

D03 kullanıcı testinden önce onlarca araç veya bölge üretme. Başarısız eğlence testi varsa D01–D03'ü tekrar düzenle; içerik miktarıyla sorunu örtme. Sonraki işlere geçiş tarih ile değil kabul ölçütü ile belirlenir.

## 11 | Test matrisi ve çalışma kuralları
| Test alanı | Zorunlu senaryolar |
|---|---|
| EditMode | Zemin sınırı, kütle/kapasite, seed/bölme, ekonomi, kurtarma modları, makine graph, final tekilleştirme. |
| PlayMode | Kazı/collider, gömülü eşya, eleme, mağaza, vinç, seyahat, ölüm, save/reload, eski kayıt migration. |
| Manuel | İlk dalıştan satın almaya, alternatif iş, görsel değişim, HUD, büyük keşif, 1–5 eğlence puanı. |
| Build / smoke | Windows bağımsız build; izole save; açılış, oynanış ve ikinci yükleme. |
| Ağ (D11) | Aynı kazı/satışa eşzamanlı istek, 2/4 oyuncu, geç katılım, kopma, tekrar bağlanma, ortak bakiye. |

Her görevde ilgili testler + tam regresyon, mümkünse ekran görüntüsü/video ve profil karşılaştırması. PASS/FAIL/NOT_RUN ayrı raporlanır. Yeni testler eski sayıları geçersiz kılmaz; sonuçlar güncel çalıştırmayla raporlanır. Kullanıcı testi olmadan eğlence PASS denmez. Üretim kayıtları ve ilgisiz commitler korunur.

Claude Desktop teknik lider ve geliştirici, Codex Desktop Developer/Reviewer; mevcut Business oturumu kullanılabilir ancak yeni oturum doğrulanır. Köprü tek Codex yazıcı sınırına uy; aynı dosya/sahneye eşzamanlı yazma yok. Üç tur inceleme sınırı, KISS, küçük kararlar bağımsız; gerekmedikçe worktree/tam kopya/cache üretme. Second Brain notlarını oku ve doğrulanmış sonuçları yaz. `/goal` görevleri 4.000 karakter altı. GitHub push/merge öncesi kapsam, kullanıcı kabulü ve çalışma ağacı kontrol edilir.

Açık teknik kararlar: zemin backend'i/çözünürlük, chunk streaming, tortu dağılımı, kesin save migration, vinç fizik modeli, gemi geçişi, otomasyon tick ve limitleri, ağ paket sürümleri, donanım/FPS hedefleri. Bunlar uygulanmış karar değil, prototip ölçüm kapılarıdır. Bu doküman kaynak kodu veya repo dosyalarını değiştirmez.
