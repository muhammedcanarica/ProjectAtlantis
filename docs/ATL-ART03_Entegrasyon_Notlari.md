# ATL-ART03 entegrasyon notları (D06.3 tarafı)

**Durum:** 09.12.2026 · ana dal `main`, ATL-D06.3 sonrası. Nerisi (ATL-ART01/02) ayrı worktree'de, `feature/atl-art01-characters` dalında. Bu belge yalnız birleşmede dokunulacak noktaları anlatır; ART03 çalışmasına müdahale etmez.

**İlke:** oynanış katmanı (`Atlantis.Player`) karakter kemiklerini okumaz. Görsel katman (`Atlantis.Presentation`) oynanışın verdiği noktalara ve durumlara uyar. Yeni karakterin bağlanması için oynanış kodunu değiştirmek gerekmemelidir.

## 1. Oyuncu görsel modeli

| Parça | Dosya | Sözleşme |
|---|---|---|
| Karakter seçimi ve yerleşimi | `Presentation/Runtime/AtlanteanPlayerVisual.cs` | Player prefab'ında; `male`/`female` prefab'larından birini oyuncunun altına kurar (`-atlantisCharacter male|female`). Bind pozu, kapsül tabanı ile birinci şahıs gözü arasına ölçeklenir (`EyeHeight` = 1,055 m bind yüksekliği, `bodyScale`). |
| Karakter bileşeni | `Presentation/Runtime/AtlanteanCharacter.cs` | Prefab kökünde. `Configure(animator, chestAnchor, Hand_L_Grip, Hand_R_Grip, bubble, sockets, eyeOffset, waveSeconds)`; yeni alan `seatClearance` (kalçanın oturma yüzeyinden yüksekliği, bind metresi, varsayılan 0,09). |
| Prefab üretimi | `Player/Editor/AtlanteanCharacterSetup.cs` | Humanoid avatar zorunlu. Beklenen kemik/soketler: `LeftEye`, `RightEye`, `Head`, `Neck`, `UpperChest`, `Oxygen_Bubble`, `Body_Clothing_Hands` (deri+giysi+el mesh'i), `Earring_L/R`, `Necklace`, `Bracelet_L/R`, `Head_Top`, `Hair_Ornament`, `Belt`, `Hand_L_Grip`, `Hand_R_Grip`. |
| Baş katmanı | `FirstPersonLook.CharacterHeadLayer` = `AtlanteanHead` | Baş, saç ve baş aksesuarları bu katmanda; birinci şahıs kamerası onu gizler, üçüncü şahısta görünür. |

Nerisi bağlanırken: aynı soket adları (veya `AtlanteanCharacterSetup` eşlemesi), Humanoid avatar, baş mesh'lerinin `AtlanteanHead` katmanında olması ve prefab'ın `AtlanteanCharacter` taşıması yeterli. `EyeOffset` ve `seatClearance` prefab'da Nerisi'nin ölçüsüne göre ayarlanır.

## 2. Animator durumları

`Atlantean.controller` (Setup üretir):

- **Base Layer:** `Idle`, `Walk`, `Swim`, `SwimIdle`. `AtlanteanCharacter.SetLocomotion(submerged, moving)` 0,16 sn çapraz geçişle seçer. Binerken `submerged = false`, hareket = oyuncu hızı (binerken 0, yani `Idle`).
- **Arms katmanı (indeks 1):** `Free`, `HoldCrab`, `DigCrab`, `HoldSnail`, `SuckSnail`, `Equip`, `Carry`, `Wave`; `SetArms(pose, stroke)` katman ağırlığını 0,18 sn'de karıştırır. `Free`'de ağırlık 0'a iner. `DigCrab` için float parametre `StrokeTime` (vuruş ilerlemesi).
- Döngü klipleri: `HoldCrab`, `HoldSnail`, `SuckSnail`, `Carry`, `IdleBlink`; ayrıca `Wave`.

ART03 için: Nerisi'nin 19 animasyonu bu durum adlarına eşlenmeli. Eksik durumlar için mevcut klip yedek kalabilir. Binme için ayrı bir "Ride/Sit" durumu henüz yok; şu an bacaklar IK ile oturtulur (madde 3).

## 3. Binme ve oturma noktaları

| Nokta | Sahip | Açıklama |
|---|---|---|
| `Seat` soketi | Sv 5 canlı modeli (Blender kemiği) | Yengeç `Body` altında (0; 0,01; 1,08) m, salyangoz `Spine.02` altında (0; 0,7748; 1,192) m. Canlı animasyonuyla hareket eder. |
| Oyuncu kökü | `CreatureCompanion.SyncRiderToSeat` | Binerken oyuncu kökü her karede `Seat` konumuna konur; yüzme ve `CharacterController` kapalı, `PlayerInteractor.Override` = canlı. |
| Kalça | `AtlanteanPlayerVisual.LateUpdate` | Görsel katman `Hips` kemiğini `Seat + seatClearance × bodyScale` noktasına taşır; uyluk ve baldırlar Humanoid kemik adlarıyla öne ve aşağı yönlendirilir. |
| Oturan göz yüksekliği | `IRiderVisual.SeatedEyeHeight` (Player arayüzü) | Görsel katman kendi rig'inden ölçer: Humanoid `LeftEye`/`RightEye` ortalaması (yoksa `Head`) − kalça + `seatClearance`. Gövde uyumu da ölçülen göz yüksekliğini kullanır, ölçüm yoksa 1,055 m. Üçüncü şahıs kamera odağı `Seat + SeatedEyeHeight`. Arayüz yoksa 0,45 m yedek değeri kullanılır. |

Nerisi için: oyuncu görsel bileşeni `IRiderVisual`'ı uygulamaya devam etmeli (Nerisi başka bir görsel bileşen kullanırsa onun uygulaması gerekir). Ayrı bir oturma animasyonu eklenirse bacak IK'sı kaldırılabilir, oynanış tarafı değişmez.

## 4. Birinci ve üçüncü şahıs kamera geçişleri

- **Birinci şahıs:** `FirstPersonLook` oyuncu kökünü yaw'da, `cameraPivot`'u pitch'te döndürür (−85..85°). Kamera pivotun çocuğu. Dik bakışta gövde geri kayar, düz bakışta öne eğilir (yalnız görsel).
- **Binince:** `CreatureCompanion.TryMount` kameranın yerel konumunu, rotasyonunu, `cullingMask`'ini ve pitch'i saklar; `AtlanteanHead` katmanını açar; pitch sınırı binerken −10..60°. `UpdateRiderView` (LateUpdate): odak `Seat + SeatedEyeHeight`, kol 6,5 m geri ve 1,1 m yukarı (canlı boyu için), 0,3 m SphereCast ile engelde kısalır, uzarken SmoothDamp 0,12 sn ile yumuşar, kısalırken anında.
- **İnince ve zorunlu inişte:** saklanan yerel konum, rotasyon, mask ve pitch geri yüklenir; `AtlanteanPlayerVisual` binme dışına döner.

Nerisi için değişiklik gerekmez. Kafa/saç mesh'i `AtlanteanHead` katmanında olmalı.

## 5. El IK ve ekipman tutuşları

- **Elde canlı (Sv 1–3):** `AtlanteanCharacter.Hold`. Kamera-göreli kadraj (görünüm 0,66 / 0,27). Canlıdaki avuç destekleri `CreatureToolVisual.MeasureHold` ile canlının mesh'inden ölçülür. İki kemikli kol IK'sı yazılı el bükümünü korur, avucu en çok 80° önkol dönüşüyle çevirir. Kullanılan kemikler: Humanoid `Left/RightHand` (grip'in ebeveyni), parmak kökleri (`Middle/Thumb/Index/LittleProximal`), `Hand_L_Grip`/`Hand_R_Grip` (avuç merkezi). El genişliği işaret–serçe parmak kökü mesafesinden ölçülür, sabit değil.
- **Diğer ekipman:** `DiverViewModel` (kazma, pompa, dedektör vb.) `chestAnchor` (UpperChest) altında, el grip'leriyle hizalanır.
- **Binerken:** kollar `Free`, el aleti yok (`ExcavationTool.ActiveTool` null), sol tık binek kazısına gider.

Nerisi için: `Hand_L_Grip`/`Hand_R_Grip` avuç merkezinde, avuç normali Humanoid T-poz kuralına uygun olmalı (avuçlar aşağı, başparmak ileri; işaret buna göre hesaplanır). Parmak kökleri Humanoid'e eşlenmeli. Ön kolun 80°'den fazla dönmesi gerekiyorsa sınır `AtlanteanCharacter.MaxForearmRoll` ile ayarlanır.

## 6. Birleşme kontrol listesi

1. Nerisi prefab'ı `AtlanteanCharacter` ile ve sözleşmedeki soketlerle üretilir; `seatClearance` ve `eyeOffset` Nerisi'ye göre ayarlanır.
2. `AtlanteanPlayerVisual`'ın `male`/`female` alanları Nerisi prefab'ını gösterir (ya da tek karakterse ikisi de).
3. Testler: `HeldCreatureLeavesTheAimClearAndSitsLowerRightAtEveryPitch` (24 durum), `RideUsesItsSeatAndCameraThenReturnsControlToTheDiver` (SeatedEyeHeight 0,3–1,4 m aralığı, koltuk hizası), tüm Ride/Companion testleri.
4. Görsel kontrol: elde tutuş 0/45/67/85°, binerken oturma ve kamera.

## 7. Unity sürümü (09.12.2026)

`main`, Unity 6000.3.9f1'den 6000.6.5f1'e yükseltildi (6000.3.9f1 bu makineden kaldırılmıştı). ART03 worktree'si hâlâ 6000.3.9f1'de. Birleşmede ART03 tarafı da 6000.6.5f1 ile açılmalı ve aynı geçişler uygulanmalı:

- `Object.GetInstanceID()` → `GetEntityId()` (kimlik metni `GetEntityId().ToString()`; sıralama için `EntityId.ToULong`).
- `Scene.handle` artık `SceneHandle`; `int` alan ve sözlük anahtarları `SceneHandle` olur.
- `Physics.BakeMesh(int, …)` → `Physics.BakeMesh(EntityId, …)`.
- Input System 1.20: `InputSystem.settings` değiştirilirken eski nesne `HideAndDontSave` ise paket onu yok eder. Testlerde ayar değiştirilecekse `PlayModeInputSettings` kullanılmalı (orijinal ve geçici nesne `DontSave` ile korunur).
- Paketler: Input System 1.20.0, URP 17.6.0, Test Framework 1.8.0, Timeline 6.6.0, uGUI 2.6.0.

`AtlanteanCharacterSetup`, Animator ve Humanoid sözleşmeleri bu yükseltmeden etkilenmedi.
