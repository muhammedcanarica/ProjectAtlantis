# ATL-D00 | Yeni oyun tasarımına geçiş planı

**v1.0 · 27.11.2026 · Unity 6000.3.9f1 · C# · URP**

Bu belge yalnız analiz ve plandır. D00'da oynanış kodu, sahne, prefab ve asset değişmedi. Ana kaynaklar [GDD v1.0](Project_Atlantis_GDD_v1.0.md) ve [TDD v1.0](Project_Atlantis_TDD_v1.0.md). Eski belgelerle çeliştikleri her konuda bu ikisi esas alınır. Eski belgeler silinmedi.

## 01 | Durum özeti

| Konu | Sonuç |
|---|---|
| V02 kapanışı | Kullanıcı manuel testi 8/8 PASS. V02 commit'leri (`d86de42`, `dbf64bb`, `74ada02`, `41a796d`, `84007d9`) push edildi. `origin/main` = `84007d9`. Ayrışma yoktu; force kullanılmadı. Çalışma ağacındaki ilgisiz değişiklikler commit'e girmedi. |
| Başlangıç testleri (D00, `84007d9` kodu) | EditMode **228/228 PASS**, PlayMode **150/150 PASS** (443 sn). Windows build `Builds/ATL-D00` **PASS** (0 hata, 0 uyarı, 105,5 MB). İzole smoke **PASS**: `-atlantisSaveRoot` ile iki açılış, 0 hata, ikinci açılış kaydı sürdürdü (dünya saati 56,1 sn), gerçek kayıt hash'i değişmedi. Smoke probu (1280×720, kamp): ort. 710/760 FPS, %1 low 198/190, 50 ms üstü kare 0, açılış takılması 4,2/3,6 sn. Ağ ve manuel NOT_RUN. |
| Kod analizi | 124 C# dosyası, 8 asmdef, 44 ScriptableObject asset'i, 5 sahne incelendi. Sınıflandırma §04'te. |
| D01 kararı | Önerilen zemin: **chunk tabanlı özel mesh heightfield**. D01'in ilk adımı, bunu küçük bir Unity Terrain ile aynı girdilerle ölçer ve seçimi bu veriye bağlar (§06). |
| Büyük içerik | D01–D03 kullanıcı eğlence testi geçene kadar yeni bölge, araç ve gemi içeriği üretilmez. |
| ATL-A01 dinamik müzik (11.12.2026) | MusicManager (Surface / Underwater / AncientRuins, 8 sn crossfade, 30–60 sn sessizlik), Master/Music/SFX/Ambience mixer, duraklatma menüsünde müzik sesi; kullanıcının Suno parçaları. TDD §33. Build `Builds/ATL-A01/Muzik_Testi.cmd`. Kullanıcı kabul etti, push edildi (ba3a284..a442da0). |
| v2 tasarım yönü (12.12.2026) | Kullanıcı kararı: cozy low poly kum kazma, gelişim ve otomasyon; bütün araçlar deniz canlısı; teslim edilen kum doğrudan para; eleme, satış, kurtarma, ekipman, oksijen/basınç/ölüm aktif oyundan çıktı. GDD v2.0, TDD §00 ve §34. Eski D07–D12 arşivde, yeni yol haritası §14. |

## 02 | V02 kullanıcı değerlendirmesi

| Ölçüt | V01 | V02 |
|---|---|---|
| Ganimet tanınırlığı / modeller | 4 | **4** |
| Tekne | 5 | **4** |
| İstasyonlar ve HUD | 5 | **3** (geriledi) |
| Batık keşif heyecanı | 2 | 3 |
| Kalıntı gizemi | 1 | 3 |
| Ekipman hissi, efektler, okyanus canlılığı | 3 | 3 |
| Devam etme isteği | 3 | **3** (değişmedi) |

Çıkarım: V02 dekor ve siluet ekledi, ama oyuncunun devam etme isteğini artırmadı. Görsel içerik eklemek tek başına motivasyonu yükseltmiyor. Bu, GDD v1.0'ın "her yatırım yeni bir eylem açmalı" ilkesini destekliyor. HUD ve istasyon okunabilirliği D03'te yeniden test edilir (GDD §08).

## 03 | Belge karşılaştırması ve çelişkiler

Eski kaynaklar: `docs/GDD.pdf` (v0.5), `docs/GDD_Kurtarma.md` (P6), `docs/TDD.md` (v0.2, §14–19), `docs/GorselStil.md` (1.1).

| Konu | Eski belge | Yeni (v1.0, esas) | Etki |
|---|---|---|---|
| Ana döngü | Tara → bul → kaz/kurtar → taşı → sat → geliştir (GDD_Kurtarma §1) | Keşfet → kaz → kurtar → işle/sat → satın al → yeni erişim (GDD §02) | Kazı ve eleme yeni çekirdek. Kurtarma ve satış korunur. |
| Kazı | Tümsekte E basışı. Kürek 1 iş, pompa 3 iş, hedef 2–6 iş (GDD_Kurtarma §3) | Gerçek zemin değişimi, tortu kütlesi, kademeli açığa çıkma (GDD §03, TDD §04) | `BuriedSalvage` DEĞİŞTİR. D01 kabulüne kadar adaptörle korunur. |
| Gelir | Ganimetin doğrudan satışı | Tortu satılmaz. Elemeden mineral ve küçük eser çıkar (GDD §03) | Yeni Processing katmanı (D02). |
| Crafting | Tezgâh, I–VI modül zinciri, kamp bankası korunur (TDD v0.2 §05, GDD_Kurtarma §5) | Karmaşık crafting ve zorunlu üs yok. Ekipman parayla alınır (GDD §01/§05) | Tezgâh ve banka EMEKLİ ET. Tariflerle kazanılmış haklar geçişte korunur. |
| Ölüm | Riskteki çanta eşyası `RecoveryBag` olarak düşer (TDD v0.2 §06) | Ortak bakiyeden tek seferlik küçük kesinti. Ganimet düşmez, bakiye negatife inmez (GDD §07, TDD §07) | `PlayerVitals` / `PlayerInventory` UYARLA. Eski çantalar yüklenebilir kalır. |
| İlerleme | Kaptan günlüğü → araştırma kaydı → tablet ipucu zinciri (TDD v0.2 §15) | Minimum hikâye. Erişim ekipman ve fiziksel keşiften gelir (GDD §08) | Zorunlu zincir EMEKLİ ET. POI ve mağaralar UYARLA. |
| Koleksiyon | Eser ve keşif günlüğü | Koleksiyon, müze, set tamamlama yok (GDD §01) | Günlük kısa konum ve hedef listesine iner. |
| Dünya | Tek Coral Gardens sahnesi | Açık okyanus + özel bölgeler, haritadan seyahat (GDD §06) | D05'e kadar mevcut sahnede konum taşıma (TDD §06). |
| Multiplayer | M3'te erken ağ deneyi (TDD v0.2 §11) | D11'de, çekirdek içerik doğrulandıktan sonra (GDD §07, TDD §09) | Ağ paketi D11'e kadar kurulmaz. Yerel otorite sözleşmesi korunur. |
| Performans | Minimum donanım 30 FPS, önerilen 60 FPS (TDD v0.2 §09) | Mevcut cihazda 1080p 60 FPS hedefi, minimum donanım iddiası yok (TDD §09) | V02 açılış takılması profil kanıtıyla incelenir. |
| Süre | 22 saat ana oyun hipotezi | Süre hedefi yok (GDD §01) | — |
| Görsel dil | Low Poly, düz renk, kodla üretilen modeller (GorselStil) | Low Poly, belirgin siluet, okunur istasyon (GDD §08) | Uyumlu. GorselStil geçerli; HUD gerilemesi not edildi. |
| Belge durumu | TDD v1.0 §01: "V02 push edilmemişti" | D00'da push edildi | Bilgi bu belgede güncellendi. |

Proje içi yönlendirme: D00'da yerel `AGENTS.md` ve `CLAUDE.md` (git dışı) v1.0 belgelerini birincil kaynak gösterecek şekilde güncellendi. `TDD.md`, `GDD_Kurtarma.md` ve `GorselStil.md` başına "çelişkide v1.0 geçerli" notu eklendi. `GDD_Kurtarma.md` girişindeki eski öncelik cümlesi bu notla tarihsel hâle geldi.

Kapsam dışı (GDD §01, kod etkisi): koleksiyon/müze/set, zorunlu üs inşası, crafting tarif zinciri, açlık/susuzluk, **ekipman dayanıklılığı**, **eser hasarı**, savaş, zorunlu süreli görev. Mevcut kodda dayanıklılık ve eser hasarı yok; eklenmeyecek.

## 04 | Sistem matrisi

Yol kısaltmaları (`Assets/Atlantis/` altında): `P` = `Player/Runtime`, `C` = `Core`, `Ed` = `Player/Editor`, `Cr` = `Creatures/Runtime`, `V` = `Presentation/Runtime`, `S` = `Persistence/Runtime`. Test sayıları dosya başına vaka sayısıdır.

| Sistem | Dosyalar / sınıflar | Bağımlılık | Testler | Karar | Gerekçe ve risk |
|---|---|---|---|---|---|
| Yüzme, input, kamera, etkileşim | `P/PlayerSwimController`, `SwimMath`, `PlayerInputReader`, `FirstPersonLook`, `PlayerInteractor`; `Player/Input/AtlantisControls.inputactions` | Player → Core, InputSystem; `CharacterController` | `SwimMathTests` 13, `SwimPlayModeTests` 17, `TraversalInputPlayModeTests` 11 | **KORU** | Alet ve araç modları eklenebilir (GDD §07, TDD §02). Risk: sol fare/RT bugün yalnız `ResourceNode` için; kürek/vakum tutma girdisi menü ve binekle çakışmamalı. |
| Oksijen, basınç, sağlık | `C/Vitals/DiverVitals`, `VitalsSettings`; `P/PlayerVitals`, `RefillZone`, `WorldBoundary` | Player → Core | `DiverVitalsTests` 11, `VitalsPlayModeTests` 9 | **KORU** | Kurallar aynen geçerli. Derinlik ilerlemesi satın alınan modüle bağlanacak. |
| Ölüm ve güvenli dönüş | `PlayerVitals.Died` → `PlayerInventory.HandleDeath` (`RecoveryBag.Spawn`), `SalvageCarrier` yükü bırakır | Player | `SavePlayModeTests` (P07 üç ölüm), `SalvageTests` | **UYARLA** | Yeni kural: ölüm başına bir kez ortak bakiye kesintisi, ganimet düşmez. Risk: `ReturnToCheckpoint` (sınırdan dönüş) kesinti yaratmamalı. Eski kayıttaki çantalar okunmaya devam etmeli. |
| Envanter | `C/Inventory/InventoryState`, `ResourceStore`; `P/PlayerInventory` | Player → Core | `InventoryTests` 21, `InventoryPlayModeTests` 9 | **UYARLA** | Tortu partisi ve mineral yığınları eklenecek (D02). Dolu çantada tortu kaybolmamalı (GDD §03). |
| Ekonomi, satış, mağaza | `C/Salvage/OperationEconomy`, `CargoEntry`; `P/BoatTerminal`, `EquipmentUpgradeDefinition` (`Content/Data/Upgrades`) | Player → Core; `Changed` → `SalvageCarrier.ApplyUpgrades` | `EconomyTests` 21, `SalvagePlayModeTests` 29 | **UYARLA** | Ortak `long` bakiye ve teslim ≠ satış hazır. Eksik: ikinci el, sipariş, gemi/makine alımı, ölüm kesintisi, kalıcı işlem tekilleştirme (TDD §05). P6 fiyatları yalnız referans. |
| Fiziksel/ortak taşıma, balon, teslimat | `C/Salvage/SalvageAuthority`; `P/SalvageWorld`, `SalvageObject`, `SalvageCarrier`, `SalvageDeliveryZone`, `SalvageSpawnPoint`, `LiftBalloonRack` | Player → Core | `SalvageTests` 16, `SalvagePlayModeTests` 29 | **KORU** (D04'te genişlet) | Kapasite toplama, balon ve yüzeyde çekme çalışıyor. Vinç, soket, bütün/parça D04 işi. Risk: `SalvageObject` oturma yüksekliğini önbelleğe alıyor; zemin kazılınca yeniden hesaplanmalı. |
| Sonar, metal dedektörü | `P/DiverInstruments`, `PointOfInterest`, `SonarPulseVisual` | Player → Core | `ExpeditionTests` 16, `SalvagePlayModeTests` | **UYARLA** | Dedektör hedefi bugün doğrudan `BuriedSalvage`; yeni gömülü nesne arayüzüne bağlanacak. El sonarı POI ipucu kilitlerine bağlı; kilit kalkmalı. |
| Kazı | `P/BuriedSalvage` (`TryDig`, `Dug`), `C/Salvage/ExpeditionState` (iş puanı), `Ed/CoralGardensGeometry` (Terrain) | Player → Core | `ExpeditionTests`, `SalvagePlayModeTests` (`MetalDetectorPinpointsAndTheDigRevealsLootExactlyOnce`) | **DEĞİŞTİR** | Sayaç tabanlı, zemin değişmiyor (GDD §03). D01'de yeni sistem paralel kurulur. Eski yığınlar D03'e kadar adaptörle çalışır, silinmez. |
| Kayıt ve yükleme | `S/SaveManager`; `C/Persistence/SaveData` (şema **2**, içerik **1**), `SaveFileStore`, `SaveValidator`, `TutorialState` | Persistence → Core, Player, Creatures | `SaveTests` 36, `SaveRootArgumentTests` 18, `SavePlayModeTests` 8 | **UYARLA** | Atomik yazım, `.bak`, karantina ve ileri şema koruması hazır (TDD §08 ile uyumlu). Yeni bloklar şema 3 ile eklenir (§07). Risk: doğrulayıcı tarif etkilerine bağlı. Crafting emekli olunca bu doğrulama da uyarlanmalı. |
| Canlılar | `Cr/MantaCreature`, `SharkCreature`, `CreatureDefinition`, `WaypointRoute`, `SonarSignal`; `C/Creatures/*` | Creatures → Core, Player | `CreatureTests` 30, `MantaPlayModeTests` 16, `SharkPlayModeTests` 13, `CompanionIntegrationPlayModeTests` 15 | **UYARLA** | Manta binek, köpek balığı sonar rolleri GDD §07 ile uyumlu. Risk: `item.saddle` ve `item.shark_sonar` bugün tarif çıktısı; satın alma yolu gelmeden tezgâh kapatılırsa iki yetenek kilitlenir. |
| Harita, günlük | `C/Exploration/MapState`, `DiscoveryState`; `P/PlayerExploration`; `V/MapHud` | Presentation → Core, Player | `ExplorationTests` 4 | **UYARLA** | Harita yeniden kullanılır. Günlük koleksiyon değil, konum ve operasyon hedefi listesi olur. D05'te seyahat hedefi seçimi. |
| HUD ve öğretici | `V/InventoryHud`, `VitalsHud`; `C/Salvage/OperationGoals` (10 P6 hedefi) | Presentation | `SalvageTests` (sırasız hedefler) | **UYARLA** | Kısa bağlamsal öğretici ve yeni hedeflere dönüşür (TDD §02). V02'de okunabilirlik geriledi; D03 kabul ölçütü. |
| Görsel üreticiler | `Ed/ModelKit`, `VisualModels`, `SeabedDetails`, `Ed/Sites/*`, `UnderwaterAtmosphereSetup` | Player.Editor | `CoralGardensLayoutTests` 15, `EveryInteractableModelSitsInsideItsGameplayCollider` | **KORU** | Low Poly kod üretim hattı GDD §08 ile uyumlu. Yeni aletler ve tortu yüzeyi aynı hatla üretilir. |
| Sahne kurucular | `Ed/PrototypeCoralGardensBuilder`, `ExpeditionAreaBuilder`, `SalvageTestAreaBuilder`, `TestTraversalSceneBuilder`, `CoralGardensGeometry` | Player.Editor → tüm runtime | `CoralGardensPlayModeTests` 16 | **KORU** | Sahne yalnız kurucudan değişir kuralı sürer. D01 için yeni `Test_Excavation` kurucusu eklenir. Risk: kurucu tüm sahneyi yeniden yazar; ganimet sırası = id. |
| Sunum (efekt, ses, canlılık) | `V/SalvageEffects`, `DiverViewModel`, `AmbientAudio`, `ProceduralAudio`, `FishSchool`, `AmbientSway`, `CreatureSwimMotion`, `CarrySway`, `LiftBalloonVisual`, `InteractionHighlight`, `WorldLabel`, `UnderwaterAtmosphere`, `FrameRateProbe` | Presentation → Core, Player, Creatures, URP | `UnderwaterAtmosphereTests` 6 + PlayMode 7, `FrameRateProbeTests` 10 | **KORU** | Olay tabanlı, oynanış durumunu değiştirmiyor (TDD §03 kuralı). Kazı efektleri yeni olaylara bağlanır. |
| Crafting, kamp bankası, kurtarma çantası | `P/CampWorkbench`, `ResourceNode`, `RecipeDefinition`, `PlanPickup`, `RecoveryBag`; `InventoryState.Bank` | Player → Core; `SaveManager` tarif etkilerini doğrular | `InventoryTests` 21, `InventoryPlayModeTests` 9, `ContentValidationTests` 10 | **EMEKLİ ET** | GDD §01/§05 kapsam dışı. Emeklilik = yeni döngü sahnesinden çıkarma. Kod, tarif asset'leri ve kayıt okuma kalır. Korunacak haklar: çanta 20 yuva, Derinlik Modülü I 180 sn / 80 m, eyer, köpek balığı sonarı, bankadaki eşyalar. |
| Zorunlu ipucu zinciri | `C/Salvage/ExpeditionState` (ipucu kilitleri), `P/CluePickup`, `TabletPickup`, `ExplorationSite`; `Content/Data/Expedition/Clue_*` | Player → Core | `ExpeditionTests` 16, `CompanionIntegrationPlayModeTests` | **EMEKLİ ET** (zincir) · **UYARLA** (POI, mağara, batık) | GDD §08: erişim ekipman ve keşiften gelir. Risk: kilit hem sonarda hem pickup'ta uygulanıyor; yalnız günlük satırını gizlemek yetmez. |
| Multiplayer | `Multiplayer/` (yalnız `.gitkeep`), `Scenes/Test_Network.unity` (boş), `com.unity.multiplayer.center` 1.0.1 | — | Ağ testi yok | **KORU** (yerel otorite) · D11 | NGO/Transport kurulu değil, kurulmayacak. Risk: taşıyıcı kimliği `GetInstanceID()`, oyuncu `player.local`; kalıcı oyuncu kimliği D11'de. |
| Boş iskeletler | `Scenes/Bootstrap.unity`, `Assets/Scenes/SampleScene.unity` | — | — | **EMEKLİ ET** (dokunma) | Build Settings'te yok. Eski TDD'deki Bootstrap servisleri uygulanmamış. Silme kararı ayrı. |

Asmdef grafiği (döngü yok):

```text
Core           → (yok, noEngineReferences)
Player         → Core, InputSystem
Creatures      → Core, Player, InputSystem
Persistence    → Core, Player, Creatures, InputSystem
Presentation   → Core, Player, Creatures, URP
Player.Editor  → Core, Player, Creatures, Persistence, Presentation, InputSystem, URP
Tests.EditMode → Core, Player, Creatures, Persistence, Presentation, Player.Editor
Tests.PlayMode → Core, Player, Creatures, Persistence, Presentation, InputSystem, URP
```

Sahneler: `Prototype_CoralGardens` (build 0) ve `Test_Traversal` (build 1) kurucularla üretilir. İkisi aynı `worldId` = `world.prototype_coral_gardens` kullanır. Yeni test sahnesine ayrı dünya kimliği verilmeli.

## 05 | Kaldırma ve emeklilik sırası

Kural: çalışan kod silinmez. Emeklilik önce yeni döngü sahnesinden çıkarmadır. Eski kayıt okuma ve eski regresyon testleri kalır. Silme ayrı karar ve kanıt ister.

| Sıra | Aşama | Yapılacak | Ön koşul |
|---|---|---|---|
| 1 | D01 | Hiçbir şey kaldırılmaz. Kazı yeni `Test_Excavation` sahnesinde paralel kurulur. | — |
| 2 | D01 | `schemaVersion` 3: yalnız ekleme, eski alanlar aynen taşınır. | v2 fixture testleri PASS. |
| 3 | D02 | Tortu ve mineral eklenir. `SellAll` ve banka satırı yeni sahnede uyarlanır. | D01 kabul. |
| 4 | D03 | Eyer, köpek balığı sonarı, çanta ve derinlik modülü mağazaya taşınır. Eski hakların karşılığı kayıt yüklemede verilir. | Satın alma yolu çalışıyor; eski hak testi PASS. |
| 4a | D03 | Eski kimlik eşlemesi: kurucudan çıkarılacak her `buriedId`, ganimet, tarif, plan ve ipucu kimliği için doğrulayıcı ve `RestoreSave` eşleme tablosu (veya "emekli, bilinen" listesi) alır. Bilinmeyen kimlik kaydı reddettirmez; satılmış/açılmış ganimet yeniden doğmaz. Bugün `SalvageWorld.RecoveredIds()` yalnız sahnede kayıtlı nesneleri topladığı için, emekli kimlikler sonraki kayıtlarda da ayrıca taşınır (düşmez). | **Sıra 5–8'in ön koşulu.** Fixture: kısmi kazı + açılmış ve satılmış sandık + takılı eyer/sonar + kısmen alınmış eski çanta; yükle → kaydet → yükle, ödül çoğalmaz, kayıt reddedilmez. |
| 4b | D03 | Bankadaki satış tanımı olmayan stoklar (lif, kristal vb.) için tek seferlik dönüşüm veya satış satırı. | Banka gizlenmeden önce; eski stok erişilemez kalmaz. |
| 5 | D03 | Yeni döngü sahnesinde tezgâh, banka ve plan etkileşimi gizlenir. | Sıra 4. |
| 6 | D03 | Ölümde çanta oluşturma kapatılır, bakiye kesintisi açılır; eldeki yükün rezervasyonu çözülür (TDD §07). Kayıtlı çantalar alınabilir kalır. | Testler: ölüm başına tek kesinti, bakiye negatife inmez, sınırdan dönüşte (`ReturnToCheckpoint`) kesinti yok, kısmen alınmış eski çantanın kalanı korunur. |
| 7 | D03 | İpucu kilitleri kaldırılır. POI erişimi keşif ve ekipmana bağlanır. `OperationGoals` yeni kısa öğreticiye geçer. | Uçtan uca D03 sahne testi. |
| 8 | D03 | Coral Gardens'ın eski tümsekleri yeni kazı adaptörüne bağlanır veya kurucudan çıkarılır. | Sıra 4a; D01 kazı sistemi Coral Gardens alanında ölçüldü. |
| 9 | D05+ | `Test_Traversal` ve P6 senaryoları uyumluluk regresyonu olarak çalışmaya devam eder. Gereksizliği kanıtlanınca ayrı kararla emekli edilir. | Yeni sahnelerde eşdeğer kapsam. |

## 06 | D01 teknik kararı: kazı zemini

### Mevcut zemin

Coral Gardens tek Unity Terrain kullanıyor: 2000 × 165 × 2000 m, heightmap 1025², örnek aralığı yaklaşık **1,95 m** (`Ed/CoralGardensGeometry.cs`). Ganimet, batık, kalıntı ve dekor editörde `SampleHeight` ile zemine oturtuluyor. Runtime'da `WorldBoundary.HasTerrainClearance` ve `SalvageObject` (oturma yüksekliği önbelleği) zemine bağlı. İki batık gövdesi ve kalıntı parçaları kendi MeshCollider'larına sahip.

### Seçenekler

| Yaklaşım | Artı | Eksi | Karar |
|---|---|---|---|
| Unity Terrain heightmap | Hazır API (`SetHeightsDelayLOD` + `SyncHeightmap`), LOD ve boyama. | Mevcut 1,95 m grid kürek için kaba. 0,5 m için bütün terrain ~4097² olmalı; bu tüm sahnenin bellek ve collider maliyetini büyütür. TerrainCollider güncelleme maliyeti ölçülmedi. | Karşılaştırma için küçük ayrı terrain ile ölçülür. |
| **Chunk tabanlı özel mesh heightfield** | 16 m chunk, 0,5 m örnek = 33 × 33 örnek, 2.048 üçgen. Yalnız değişen chunk yeniden kurulur. Çözünürlük ve taban kazı alanına özel. Kayıt doğrudan chunk deltası. | Mesh, normal ve MeshCollider kodu yazılmalı. Collider pişirme süresi ölçülmedi. | **Önerilen.** |
| Voxel / SDF | Tünel ve alttan oyma. | 3B örnek, yüzey çıkarma, collider, kayıt ve ileride ağ maliyeti yüksek. GDD §03 tünel istemiyor. | Şimdilik hayır. |

Gerekçe: kazı alanları küçük ve özeldir (GDD §03: "özel kazı alanlarında daha derin kazı"). Bütün okyanus tabanının kazılabilir olması gerekmez. Özel mesh, yalnız kazı alanında ince çözünürlük ve tam kontrol verir. Mevcut büyük Terrain uzak zemin olarak kalır. Bu seçim **ölçümle teyit edilir**; ölçülmüş performans yoktur.

Coral Gardens entegrasyonu (D03, D01'de değil):
- Kazı alanının altındaki terrain `TerrainData.SetHoles` ile açılır, mesh yaması yerine geçer. Delik maskesi 1024², hücre 1,953125 m. 8 hücre = 15,625 m olduğundan yama dış sınırı delik grid'ine hizalanır (chunk boyutu buna göre seçilir veya kenar chunk'ı kırpılır); yamanın kenar örnekleri terrain yüksekliğine dikilir.
- Zemin sorguları (`WorldBoundary.HasTerrainClearance`, `SalvageObject` oturma, kurucunun `SampleHeight`'i) delikte terrain yerine yamayı sorgulayan tek bir zemin sorgusuna yönlendirilir.

### Heightfield sınırları

- Her XZ konumunda tek yükseklik vardır. Tünel, alttan oyma, çıkıntı ve mağara yapılamaz.
- Dik duvarlar gerilmiş üçgen üretir. Kazı eğimi sınırlandırılmalı (öneri: komşu örnek farkı ≤ 1 m).
- Bir nesnenin altını boşaltmak onu "asılı" bırakmaz; nesne fizik veya oturma kontrolüyle düşmelidir.
- Derin mağaralar el yapımı mesh ve kaldırılabilir kaya/kapalı girişlerle yapılır (TDD §04). Gerçek voxel ihtiyacı doğarsa ayrı teknik karar gerekir.

### Algoritma (D01)

1. Alet ışını (`PlayerInteractor` mevcut ışın düzeni) kazılabilir yüzeye değer; menzil ve zemin tipi doğrulanır.
2. Etki yarıçapındaki örnekler, alet derinliği kadar ve bölge tabanının altına inmeden düşürülür. Yalnız **aşağı** kazılır; zemin yükseltme D01 kapsamında değil. Bu sayede oyuncu veya nesne zemin içine gömülemez.
3. Çıkarılan hacim render yüzeyinin üçgenleri üzerinden hesaplanır: her üçgen için **yatay (XZ izdüşümü) alan** × üç köşenin ortalama düşüşü; 3B eğik yüzey alanı kullanılmaz. Böylece iç örnekler 0,25 m², yama/bölge kenarındaki örnekler daha az ağırlık alır ve chunk sınırında çift sayım olmaz. (Örnek başına sabit 0,25 m² yalnız iç bölgede doğrudur; kenarda fazla tortu üretir.) Gram = hacim × zemin yoğunluğu, tamsayı; yuvarlama kalanı taşınır ve kayda yazılır. Test: aynı kazı dizisi araya kaydet/yükle girse de aynı toplam gramı verir.
4. Kapasite yetersizse istenen düşüş kapasiteye göre ölçeklenir. Kapasite kontrolü, gram ve kayıt aynı **uygulanmış** (quantize edilmiş, mm) yükseklik farkından hesaplanır. Hiç tortu yok olmaz veya kendiliğinden oluşmaz.
5. Yüzey ve tortu stoğu tek işlemde değişir. Aynı komut tekrar gelirse ikinci tortu oluşmaz (komut id'si).
6. Değişen chunk ve sınır komşuları kirli işaretlenir. Mesh, normal ve collider aynı revizyonda, kare başına bütçeyle yenilenir.
7. Gömülü nesne opak yüzeyin altında doğal olarak görünmez. Etkileşim üç koşul birlikte sağlanınca açılır: üst ayak izindeki örneklerin belirli oranı nesnenin üstünün altında (öneri %60), yeni collider yayımlanmış ve nesnenin yukarı çıkış yolu açık (V02'deki balon yükü testi gibi yukarı BoxCast). Erken erişim ve kalan zemine takılma engellenir.
8. Kazı alanındaki yüklerin oturma yüksekliği yeniden hesaplanır.

Kürek: basış başına bir darbe, küçük yarıçap, daha derin. Vakum: tutuldukça sabit aralıklı tick, geniş yarıçap, sığ. Menü açılınca, hedef kaybolunca veya bırakılınca durur. Parametreler alet tanımında (ScriptableObject) tutulur.

## 07 | Kayıt uyumluluğu ve migration

Mevcut: şema 2, içerik 1, `SaveData.Migrate` v1 → v2. Yazım: `world.json.tmp` → flush → yeniden oku ve doğrula → `File.Replace` ile `.bak`. Bozuk asılda geçerli yedek, ikisi de bozuksa karantina. Daha yeni şema yazmayı engeller. Testler `-atlantisSaveRoot` ile izole kök kullanır.

| Konu | Politika |
|---|---|
| Şema | D01'de `schemaVersion = 3`. Yalnız yeni bloklar eklenir: `excavation` (bölge id, grid/baseline sürümü, değişen chunk'lar: koordinat, revizyon, başlangıca göre mm cinsinden derinlik), tortu stoğu (gram, `long`). v1 → v2 → v3 zinciri korunur. |
| Kodlama | Chunk derinlikleri mm `ushort`. JsonUtility round-trip'i fixture ile doğrulanır; gerekirse `int[]` veya base64. |
| Eski kayıt | Bakiye, kargo, yükseltmeler, envanter, banka, tarif bonusları, kurtarılmış ganimet, bırakılan yükler, POI/ipucu, canlı bağları ve eski gömü ilerlemesi aynen taşınır. Sessiz sıfırlama yok. |
| Eski kazı | `buriedId → progress` uyumluluk verisi olarak kalır. Bu sayaçtan çukur veya tortu türetilmez. Tamamlanmış gömü tekrar ödül vermez. |
| Crafting hakları | Çanta 20, Derinlik I (180 sn / 80 m), eyer, köpek balığı sonarı korunur. D03'te mağaza ekipmanı karşılığı olarak temsil edilir; geriletilmez. |
| Yedek | İlk v3 yazımından önce v2 dosyası `.bak` rotasyonundan ayrı bir kopya olarak saklanır (ör. `world.v2.json`). |
| Baseline uyuşmazlığı | Kazı alanı içeriği değişirse eski delta körlemesine uygulanmaz. Açık migration yapılır; yapılamıyorsa delta saklanır, uygulanmaz, kullanıcıya bildirilir ve **o bölge kazıya kapatılır** (aksi hâlde satılmış tortu yeniden çıkarılabilir). |
| Yükleme sırası | Bugünkü `SalvageWorld.RestoreSave` sırası: eski kazı (gizli ganimet açılır) → kurtarılmış id'ler (dünyadan çıkarılır) → kalan yüklerin konumu. Bu sıra çift ödülü önler, korunur. Yeni zemin deltası ve açıklık hesabı bu zincirin **önüne** eklenir. |
| Eski kimlikler | İçerikten çıkarılan kimlikler (yığın, ganimet, tarif, plan, ipucu) için eşleme veya "emekli, bilinen" listesi. Doğrulayıcı bunları reddetmez; `RestoreSave` satılmış ganimeti yeniden doğurmaz; emekli kurtarılmış kimlikler her yeni kayıtta korunur (§05 sıra 4a). |
| D01 izolasyonu | `Test_Excavation` ayrı `worldId` kullanır. Coral Gardens kaydı D01'de yalnız v2 → v3 ekleme migration'ından geçer. |

Fixture testleri (EditMode + PlayMode): dolu v2 ekonomi, tarif bonusu, kısmi ve tamamlanmış gömü, eksik eski bloklar, alınmamış kurtarma çantası, eyer/sonar sahipliği; v3 round-trip; bozuk v3 → yedek; yalnız yedekten açılan v2'nin ilk v3 yazımından önce ayrı korunması; uyuşmayan baseline (açılmış ama alınmamış sandık dahil: delta uygulanmazsa sandık erişilebilir konuma taşınır veya açık kalır, yeniden gömülmez); emekli kimliğin iki ardışık kayıttan sonra da korunması. Testler üretimdeki yazıcı (`JsonUtility`) ve okuyucu (`SaveData.ParseJson`) yolunu kullanır. İleri şema testi sabit `3` yerine `CurrentSchema + 1` ile yazma engelini sınar (bugün `SaveTests` 3 kullanıyor; D01'de güncellenmeli). Gerçek kullanıcı kaydı üzerinde test yapılmaz.

## 08 | D01–D12 bağımlılıkları ve kabul

| İş | Bağımlılık | Çıkış ölçütü (TDD §10) | D00 notu |
|---|---|---|---|
| D01 Fiziksel kazı | D00 | Kürek/vakum farkı, gerçek zemin ve collider, kütle korunumu, kalıcılık, ölçülmüş performans | §09 görev planı. |
| D02 Tortu ekonomisi | D01 | Envanter, kısa eleme, sabit seed, satış, çift ödül yok | `ResourceStore`, `OperationEconomy.TrySellResource` kullanılır. |
| D03 Oynanabilir döngü | D01, D02 | İlk tekne/bölge, hazine, satış, yeni işlev açan satın alma; **kullanıcı eğlence testi** | Kapı: geçmezse D01–D03 düzenlenir. Emeklilik sıra 4–8 burada. HUD okunabilirliği tekrar puanlanır. Ek kabul: başlangıç setiyle, nadir ganimet beklemeden ilk anlamlı satın almaya ulaşılır (GDD §02). **D03.1 kullanıcı kabulü 02.12.2026** (TDD §22). |
| D04 Kurtarma | D01 (açığa çıkma), D03 | Basit ve çoklu bağlantı, parça/bütün, solo mümkün | `SalvageAuthority` genişletilir. **D04 uygulandı 02.12.2026** (TDD §23), kullanıcı kabulü bekleniyor. |
| D05 Büyük kazı (yeni, 02.12.2026; eski "Dünya" maddesi sonraya kaydı, GDD §00; **kabul edildi 03.12.2026** (5 kriter 4/5), TDD §24) · eski: D05 Dünya | D03 | Harita seyahati, basınç/doğal engel, kalıcı ve yenilenen alanlar | Önce aynı sahnede konum taşıma; streaming profil kanıtıyla. |
| D06 Biyolojik kazı canlıları (03.12.2026; GDD §00.1; D06.0 ilk iki küçük canlı: yengeç = kürek, salyangoz = vakum; büyüme, komut, binme, otomasyon D06.1+; D06.0 uygulandı, TDD §25, kullanıcı puanı 61/70; D06.0.1 Atlantisli karakterler ve elde tutuş uygulandı 04.12.2026, TDD §26; karakter modellemesi son aşamaya ertelendi 05.12.2026; D06.1 canlı gelişimi (yengeç/salyangoz 3 seviye, mağaza, kayıt) uygulandı 06.12.2026, TDD §27, kullanıcı kabul etti ve push edildi (6408575); D06.2 komutla çalışan canlılar uygulandı 08.12.2026, TDD §29, kullanıcı kabul etti ve push edildi; D06.2.1 canlı tutuşu düzeltmesi (sağ alt tutuş, alttan destek, Sv 4 yalnız sahada) uygulandı 08.12.2026, TDD §30, kullanıcı kabul etti ve push edildi; D06.3 binilebilir Sv 5 canlılar (binme, üçüncü şahıs kamera, binek kazısı) uygulandı 08.12.2026, TDD §31, kullanıcı kabul etti ve push edildi; D06.3 devamı 09.12.2026: binme bağlantısı görsel katmana taşındı (IRiderVisual), ART03 entegrasyon notları `docs/ATL-ART03_Entegrasyon_Notlari.md`, Codex inceleme düzeltmeleri, kullanıcı kabul etti ve push edildi; D06.3 kenar sıçrayışı 09.12.2026: tırmanış kalkmadan önce denetlenen kenar sıçrayışına çevrildi, proje Unity 6000.6.5f1'e yükseltildi, TDD §31.2, Codex incelemesi PASS, kullanıcı kabul etti ve push edildi 837a68f..9d552e5; ardından sıçrayış ortasında ölüm/kayıt testleri Codex Developer ile eklendi; D06.3.1 10.12.2026: binek tank kontrolü + ileri yengeç/salyangoz yürüyüşü, tortu kapasitesi ve kazı dengesi, dolu çantada kazı durur, TDD §32 ve [ATL-INT01 devir notu](ATL-D06.3.1_Entegrasyon_Notlari.md), D07 için tekne kapasitesi gereksinimi belgelendi; kullanıcı kabul etti ve push edildi 5e6d02e..f569c99; ATL-INT01 10.12.2026: ART05 karakter seçimi (Keşifçi, Mercan Bekçisi, Nerisi FPS, D06.2.2) D06.3.1 ile main'de birleşti (8028300), elde salyangoz kısa basışı düzeltildi (1603f1c), build Builds/ATL-INT01; D07 başlamadı) · eski: D06 Gemi / makineler | D02, D04, D05 | Satın alma/ikinci el, sürüş/uzaktan kontrol, kapasite | Araç durum makinesi TDD §06. |
| DEV01 Geliştirici Modu (07.12.2026, TDD §28, kılavuz `docs/ATL-DEV01_Gelistirici_Modu.md`; kullanıcı kabul etti, push edildi 9c2e369; DEV01 + D06.1 manuel test 8/8 PASS 08.12.2026) | — | F10 paneli, izole kayıt, yayın build'inde yok | **Standart:** her yeni görev test kontrollerini Developer Panel'e ekler ve raporda listeler. |
| D07 Canlılar | D05 | Mini oyun, yardımcı ve tehlikeli davranış, güvenli dönüş | Mevcut manta/köpek balığı kodu uyarlanır. |
| D08 Otomasyon | D01, D02, D06 | Port bağlantısı, tek hat, gerçek stok, durma/bildirim, reload | Otomatik kazıcı oyuncu ile aynı kazı komutunu çağırır. |
| D09 Final | D04, D05, D08 | Operasyon hedefleri ve sarayın fiziksel açılması, tek sefer | — |
| D10 Görsel / ses | D09 (sürekli küçük işler önce) | Low Poly bütünlük, okunabilirlik, performans | V02 açılış takılması burada değil, D01/D03 ölçümünde profil edilir. |
| D11 Co-op | D09 | 2 ve 4 gerçek oyuncu, ortak bakiye/dünya, geç katılım | Risk: geç ağ, otorite sözleşmesi D01'den itibaren komut + doğrulama + requestId ile korunmalı. |
| D12 Yayın kabulü | D10, D11 | Solo/co-op baştan sona, denge, kayıt, performans | — |

Gözlem: D07 ve D08 birbirinden bağımsız, sırası değiştirilebilir. D10'un yalnız sonda olması V02'deki HUD gerilemesini geç yakalatır; her aşamada küçük HUD kontrolü önerilir.

## 09 | D01 görev planı

**Kapsam:** yeni `Test_Excavation` sahnesi, kürek ve vakum, fiziksel zemin değişimi, tortu miktarı, gömülü nesne açığa çıkışı, kayıt/yükleme, performans. Coral Gardens oynanışı değişmez. Mineral eleme ve satış D02.

| # | İş | Dosya / sahip | Kabul |
|---|---|---|---|
| 1 | Saf kazı kuralları: grid, taban, fırça, hacim → gram, kapasite kırpma, komut tekilleştirme | `Core/Excavation/*` (yeni klasör, Core asmdef; yeni asmdef gerekmez) | EditMode: taban altına inmez, sınır örneği bir kez sayılır, hacim = gram, kısmi kazı, tekrar komut ikinci tortu üretmez. |
| 2 | Zemin karşılaştırması | `Player/Runtime/Excavation/*` + test | Aynı 200 darbe dizisi: özel mesh (Mesh + MeshCollider) ile 33² Unity Terrain (`SetHeightsDelayLOD` + `SyncHeightmap`). Güncelleme ms, collider ms, GC. Sonuç belgelenir, biri seçilir. |
| 3 | Seçilen yüzey: chunk mesh, normal, collider, kirli chunk bütçesi | `Player/Runtime/Excavation/*` | PlayMode: ışın isabeti = görsel yükseklik = collider; chunk sınırında dikiş yok; oyuncu ve nesne zemin altına düşmez. |
| 4 | Kürek ve vakum aletleri, girdi (tıkla / tut) | `Player/Runtime`, `Content/Data` alet tanımı, `PlayerInputReader` | PlayMode: kürek basış başına bir darbe; vakum tutuldukça tick, bırakınca/menüde durur; iki alet ölçülebilir şekilde farklı. |
| 5 | Tortu stoğu ve kapasite | `InventoryState` uzantısı | Dolu kapasitede kazı kırpılır; tortu kaybolmaz. |
| 6 | Gömülü nesne açığa çıkışı | yeni bileşen + mevcut `SalvageObject` | Kapalıyken etkileşim yok; eşikte açılır; tek kez; oturma yüksekliği güncellenir. |
| 7 | Kayıt v3 | `SaveData`, `SaveManager`, `SaveValidator` | v2 fixture → v3; kaydet/yükle aynı çukur, gram ve açıklık; bozuk kayıt yedeğe döner. |
| 8 | Sahne kurucu ve görseller | `Player/Editor/TestExcavationSceneBuilder.cs`, `VisualModels` (kürek/vakum modelleri mevcut Gear_*), Presentation efektleri | Sahne kurucudan üretilir; ayrı `worldId`; yumuşak sığ yama + derin özel yama + bir gömülü sandık. |
| 8a | Kayıt yolu ayrımı | `TestTraversalSceneBuilder`, kurucudan yeniden üretilen `Test_Traversal.unity`, `SavePlayModeTests` (kayıt dizini beklentisi) | `Test_Traversal` kendi `worldId`'sini alır; izole kök olmadan açılınca Coral Gardens kaydını okuyup karantinaya taşıyamaz; testler yeni dizini bekler ve PASS. |
| 9 | Performans | `FrameRateProbe`, standalone build | 1080p, aynı poz: boşta, tek chunk kazısı, sınır geçen sürekli vakum. Ort. FPS, %1 low, CPU/GPU ms, GC, mesh/collider ms, draw call, açılış, kayıt boyutu ve yükleme süresi. Hedef 60 FPS (TDD §09), iddia yalnız ölçümle. |
| 10 | Regresyon | Unity Test Runner | EditMode + PlayMode tam PASS, build + izole smoke PASS. |

Çalışma düzeni: Claude teknik lider; Codex Developer sırayla (tek yazıcı); Reviewer salt okunur ve en fazla üç tur. Unity testleri ve build Claude tarafından açık Editor'da çalıştırılır.

Kapsam dışı (D01): zemin yükseltme/döküm, eleme, satış, Coral Gardens entegrasyonu, ağ, yeni bölge içeriği.

## 10 | Riskler

| Risk | Etki | Önlem |
|---|---|---|
| Collider yeniden pişirme süresi | Kazı sırasında takılma | D01 #2 ölçümü; kare başı chunk bütçesi; gerekirse `Physics.BakeMesh` (yalnız ölçüm gösterirse). |
| Görsel ve fizik yüzeyi farkı | Oyuncu/nesne zemine düşer | Aynı revizyonda yayımlama; yalnız aşağı kazı; PlayMode testi. |
| Kazı alanında büyük MeshCollider'lar (batık, kalıntı) | Model altı boşalır, rota bozulur | D01 alanında yok; D03'te batık/kalıntı ayak izleri kazı sınırı dışında. |
| `SalvageObject` oturma önbelleği | Yük havada kalır | Kazı sonrası yeniden hesaplama testi. |
| Crafting emekliliği | Eyer/sonar/derinlik kilitlenir | Emeklilik sıra 4 önce. |
| Eski kayıt | İlerleme kaybı | v3 yalnız ekleme; ayrı v2 kopyası; fixture testleri. |
| Aynı `worldId` (Coral Gardens ve Test_Traversal) | `Test_Traversal` izole kök olmadan açılırsa Coral Gardens kaydını okur; sahneye özgü POI doğrulanmazsa kayıt karantinaya taşınabilir | D01 #8a: her sahneye ayrı kimlik; testlerde izole kök. |
| Eski kimliklerin içerikten çıkması | Geçerli eski kayıt reddedilir veya satılmış ganimet geri gelir | §05 sıra 4a, emeklilikten önce. |
| V02 açılış takılması 4,2–4,4 sn | İlk izlenim | Nedeni doğrulanmadı; D01 build'inde profil ile incelenir, shader varsayılmaz. |
| Eğlence riski | Fiziksel kazı tek başına sıkıcı olabilir (V02 devam isteği 3/5) | D03 kullanıcı testi kapısı; içerik miktarıyla örtülmez. |
| Geç multiplayer | D11'de büyük yeniden yazım | Komut/otorite/requestId sözleşmesi D01'den. |

## 11 | Açık kararlar (kullanıcı)

1. D01 zemin backend'i: ölçüm sonrası kesinleşir (öneri özel mesh).
2. Kazı çözünürlüğü (0,5 m) ve chunk boyutu (16 m): D01 hipotezi.
3. Zemin yoğunluğu, kürek/vakum hızı ve kapasite değerleri: D01 başlangıç değeri, D03'te dengelenir.
4. Ölüm kesintisi tutarı ve üst sınırı (GDD §07 açık).
5. Eski crafting haklarının mağazadaki karşılığı (D03).
6. Coral Gardens'ın eski tümseklerinin kaderi: adaptör mü, kaldırma mı (D03).
7. `Bootstrap.unity`, `SampleScene.unity` ve `Test_Network.unity` iskeletlerinin silinmesi (ayrı karar).

## 12 | Ajanlar ve kanıt

| Kimlik | Rol | Görev | Durum |
|---|---|---|---|
| `developer-542214` | Codex Developer (Business oturumu, `plan: team`) | Sistem envanteri ve sınıflandırma, salt okunur | done, dosya değiştirmedi |
| `researcher-1c0574` | Codex Researcher | Zemin, D01 ve kayıt şeması analizi, salt okunur | done, dosya değiştirmedi |
| Reviewer | Codex Reviewer | Bu belgenin bağımsız incelemesi | §13 |

Ajan raporları kanıt kabul edilmedi. Şema sürümü (`SaveData.CurrentSchema = 2`), terrain boyutu (1025², 2000 m), ölüm akışı (`PlayerInventory.HandleDeath` → `RecoveryBag.Spawn`) ve `worldId` kaynak koddan ayrıca doğrulandı. Testler açık Editor'da yeniden çalıştırıldı.

## 13 | Bağımsız inceleme

Reviewer `reviewer-533f61` (Codex, salt okunur), iki tur; dosya değiştirmedi.

| Tur | Bulgular | Sonuç |
|---|---|---|
| 1 | Kritik 2: eski kimliklerin içerikten çıkması kaydı reddettirebilir veya satılmış ganimeti geri getirebilir; örnek başına sabit hacim yama kenarında fazla tortu üretir. Önemli 4: delik grid'i hizası ve zemin sorguları, migration testinin gerçek okuma yolu ve ileri şema, banka stoku ve ölüm testleri, `Test_Traversal` ortak kayıt yolu. Küçük 4. | Tümü işlendi (§03, §05 4a/4b/6/8, §06, §07, §08, §09 8a, §10). Hacim bulgusu iç bölgede geçersizdi (trapez ağırlığı doğru), kenar için geçerliydi; üçgen tabanlı hesap her iki durumu da çözer. |
| 2 | Kritik 0. Önemli 3: hacimde yatay alan, emekli kimliklerin sonraki kayıtlarda korunması, `worldId` değişikliğinin sahne ve test kapsamı. | Tümü işlendi. |

Kalan kritik bulgu yok. Unity, build ve migration testleri incelemede NOT_RUN; belgedeki test sonuçları Claude'un D00 koşusudur (§01).

## Yol haritası güncellemesi (29.11.2026, öneri; kullanıcı onayı bekliyor)
- D01 kazı serisi kullanıcı geri bildirimiyle beş tur ilerledi: D01.1 ince ızgara, D01.2 iki profil, D01.3 dört ekipman, D01.4 sade Arcade profil C, D01.5 yumuşak kum (TDD §13–§17). Profil C tercih edilen temel; D01 serisinin kabulü kullanıcı testine bağlı.
- Kullanıcı isteğiyle sıradaki teknik adım **D02.0 — Coral Gardens kazı entegrasyonu** (plan: `docs/ATL-D02.0_Entegrasyon_Plani.md`). Bu, §05 sıra 8'deki "eski tümseklerin yeni kazıya bağlanması" işinin teknik ön hazırlığını öne alır; tümseklerin dönüşümü ayrı onayla kalır.
- Ad kararı (kullanıcı, 29.11.2026): D02.0 okyanus entegrasyonu, D02.1 mineral ekonomisi (§08'deki "D02 Tortu ekonomisi" D02.1 olarak okunur). D01 serisi kabul edildi ve push edildi (`7bf050d`); ekipman kalitesi D03'te yeniden ele alınacak. D02.0 uygulandı (TDD §18), kullanıcı kabulü bekleniyor.

## 14 | v2 yol haritası (12.12.2026, kullanıcı kararı)
Kaynak: GDD v2.0 §00. Sayısal değerler (Atlantis boyutu, toplam süre, fiyatlar, kazı güçleri) oynanış testinden sonra belirlenir.

| İş | Kapsam | Bağımlılık |
|---|---|---|
| C01 Sadeleştirme | Teslimde doğrudan para, eski sistemler aktif oyunda kapalı, yeni başlangıç görevleri, kayıt uyumu (TDD §34). | — |
| C02 Canlı filosu ve kazı otomasyonu | Tür–alet ayrımı, kalıcı canlı kimliği, aynı türden çok canlı, kazı alanı, otomatik teslim ve dönüş, yönetim ekranı, kayıt (TDD §35). | C01 |
| C03 Balina taşıma ve lojistik | Taşıyıcı balina (5 seviye, Blender modeli), kazıcılardan toplama, hedef paylaşımı, gemiye teslim, binek, kayıt, verimlilik ölçümü (TDD §36). | C02 |
| C04 Gemi gelişimi ve filo kapasitesi | Beş gemi seviyesi (Blender modelleri), ortak filo kapasitesi, gemi yükseltme, mağaza/yönetim ekranı bilgisi, kayıt, 64 canlı stres (TDD §37). | C03 |
| C05-A Ahtapot ve Istakoz | İki yeni kazıcı (Blender modelleri, 5 seviye): çok kollu eş zamanlı kazı, çift kıskaçlı ağır kazı; mağaza, filo, gemi kapasitesi, otomasyon, balina, binek, kayıt; 10/25/50/64 karma filo stresi (TDD §38). | C04 |
| C05 Atlantis ilerlemesi | Kumun altındaki şehir bölümleri, açığa çıkma ölçümü, alan açılması. | C01 |
| C06 Final | Şehir görünümü, final müziği, credits; tek sefer. | C05 |
| C07 Denge ve cozy görsel bütünlük | Oynanış testine göre fiyat/kapasite/süre; low poly okunabilirlik; performans. | C03, C05 |
| C08 Yayın kabulü | Baştan sona solo oyun, kayıt, performans, kullanıcı kabulü. | C06, C07 |

Arşivlenen görevler (geçersiz, kod silinmedi): §08 tablosundaki D07 Canlılar (manta/köpek balığı mini oyunları ve tehlikeler), D08 boru/port tabanlı otomasyon, D09 operasyon hedefli saray finali, D10 eski Low Poly görsel geçişi (C07'ye taşındı), D11 Co-op (kapsam dışı), D12 (C08 ile değişti). Ayrıca D02.1 eleme/mineral ekonomisi, D03 ekipman genişletmesi, D04 büyük kurtarma ve P5 ipucu zinciri aktif oyundan çıktı. Önceki belgeler: `docs/archive/`.

