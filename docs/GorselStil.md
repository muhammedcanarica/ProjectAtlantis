# Project Atlantis — Görsel Stil Rehberi

Sürüm: 1.0 (V01, 27.11.2026) · Kapsam: Coral Gardens prototipi · Durum: GDD/TDD'deki "görsel dil serbest alan" kapsamında yaratıcı öneri; son kalite onayı kullanıcıda.

## 1. Hedef

Okunabilirlik önce gelir. Oyuncu bir nesneye baktığında 1–2 saniye içinde ne olduğunu, kabaca ne kadar ağır olduğunu ve onunla ne yapacağını anlamalı. Stil: **stilize, yarı gerçekçi, düşük poligon, düz renkli**. Doku yok; okunurluk siluet, oran ve malzeme renginden gelir. Su altı atmosferi (sis, renk geçişi, caustics, Snell penceresi) korunur; modeller bu atmosferin içinde okunacak şekilde tasarlanır.

## 2. Üretim yöntemi

- Blender bu makinede yok. Tüm modeller Unity içinde **kodla** üretilir: `Assets/Atlantis/Player/Editor/VisualModels.cs` (tarifler), `ModelKit.cs` (MeshBuilder: kutu, torna/lathe, silindir, disk, küre, torus, ekstrüzyon, gövde loft).
- Menü: **Atlantis → Build Visual Models**. Sahne kurucu (`Atlantis → Build Prototype_CoralGardens Scene`) önce modelleri yeniden üretir; placeholder geri gelmez.
- Çıktılar: `Assets/Atlantis/Content/Models/{Ad}.prefab`, mesh'ler `Models/Meshes`, malzemeler `Models/Materials` (`Visual_*`, `Fx_*`).
- Harici asset, paket, doku, ses dosyası **yok**. Lisans sorusu yok: her şey projenin kendi kodundan üretilir.
- Sesler de koddan üretilir (`Presentation/Runtime/ProceduralAudio.cs`: sinüs tonları ve filtrelenmiş gürültü).

## 3. Model kuralları

| Kural | Değer |
| --- | --- |
| Ölçek | 1 birim = 1 m |
| Pivot | Alt orta (zemine oturur) |
| İleri yön | +Z |
| Malzeme | Paletten; mesh başına alt-mesh = palet malzemesi; GPU instancing açık |
| Kenarlar | Sert kenar için profil noktası tekrarlanır; normaller yeniden hesaplanır |
| Collider | Modelden **ayrı**: oyun kökünde basit Box/Capsule; büyük batıklarda MeshCollider |
| Prefab yapısı | Oyun kökü (collider + bileşenler + id/ağırlık/değer) → "Model" çocuğu (prefab örneği) |
| Gölge | Dünya modelleri gölge atar; birinci şahıs ekipman atmaz |

Bir test (`EveryInteractableModelSitsInsideItsGameplayCollider`) her etkileşimli nesnenin gerçek bir model kullandığını (Cube/Sphere/Cylinder/Capsule değil) ve modelin collider'dan kaymadığını doğrular.

## 4. Palet ve malzeme dili

Renk tek ayırt edici değildir; her grubun ayrıca siluet işareti vardır.

| Grup | Renk | Siluet işareti |
| --- | --- | --- |
| Değerli ganimet | Altın, bronz (hafif parlak) | Yuvarlak, kabartmalı, küçük |
| Hurda / metal | Pas, koyu demir | Köşeli, kırık kenarlı yığın |
| Tarihî eser | Mermer, pişmiş toprak, yosun izi | Heykel, amfora, sütun formları |
| Hikâye eşyası | Kâğıt/deri (günlük), sarı kutu (araştırma), taş + parlayan glif (tablet) | Üç farklı form: kitap, sert dosya, taş levha |
| Satış | Yeşil | Kürsü + para kesesi |
| Mağaza | Turuncu | Çerçeveli dolap, asılı ekipman |
| Teslimat | Sarı-siyah şerit | Kafes/beşik, köşe ışıkları |
| Oksijen | Mavi | Dik tüp + hortum |
| Balon rafı | Turuncu balon | Raf üzerinde seviye başına bir katlanmış balon |
| Kamp tezgâhı / banka | Ahşap / koyu metal | Masa + aletler / kilitli sandık |
| Ticaret batığı | Yıpranmış ahşap, yosun | Açık güverteli loft gövde, sancakta yırtık, kırık direk |
| Araştırma gemisi | Beyaz/mavi/kırmızı boyalı çelik | Laboratuvar kabini, radar, A-çerçeve vinç |
| Harabe | Soluk taş, mavi glif | Sütun, sütun tamburu, duvar, glif levhası, ortası açık kürsü |

## 5. Ağırlık ve ölçek

Ağırlık sınıfı boyuttan okunur. Küçük değerliler (sikke 24 cm, yüzük 16 cm) bilerek **büyütülmüştür**; gerçek boyutta zeminde kaybolurlar. Ağır sınıf (heykel, top, gemi parçası) diz–bel boyunda; balon gerektiren yük açıkça "elle taşınmaz" görünür.

## 6. Etkileşim geri bildirimi

- **Vurgu** (`InteractionHighlight`): bakılan nesne malzeme rengini MaterialPropertyBlock ile açar. Yetersiz kapasite/alet gibi engellerde kehribar tonuna kayar. Duvar arkası gösterilmez (yalnız etkileşim ışını hedefi); gömülü nesneler kazılana kadar görünmez.
- **Etiketler** (`WorldLabel`): istasyon adları kameraya döner, 16 m ötesinde gizlenir, derinlik testlidir (`Atlantis/WorldLabelText` shader'ı) — gövde ve platform arkasından görünmez.
- **Efektler** (`SalvageEffects`, `LiftBalloonVisual`): kazıda kum patlaması ve küçülen tümsek, bırakmada kum bulutu ve tok ses, balonda şişme + halat + kabarcık, teslimatta beşik ışıklarının yanması + çan, satış/alışta para sesi.
- **Birinci şahıs ekipman** (`DiverViewModel`): etkin alete göre sonar, dedektör, kürek veya pompa; balon varsa sol elde katlanmış balon.

## 7. HUD

Bilgi bağlama göre görünür: sonar paneli yalnız tarama/bekleme/kişi/dedektör varken; yük çubuğu yalnız taşırken; kazı çubuğu yalnız bulunmuş gömü hedeflenirken. Çubuklar sayıyı tekrar eder (renk tek başına bilgi taşımaz). 1280×720, 1920×1080 ve 2560×1440'ta kontrol edildi.

## 8. Dekor

Mercan dalı/beyin/yelpaze, deniz yosunu, kabuk, kalas, fıçı. Tohumlu (2026) yerleşim, 6 bölge, ~109 parça. Etkileşimli nesnelere, ikmal/teslim alanlarına 3 m'den yakın konmaz; collider yok; statik. Dekor ganimetten daha soluk ve daha küçük kontrastlıdır ki ganimetle karışmasın.

## 9. Bilinen sınırlar / sonraki adım

- Köpek balığı, vatoz, eski ilk tablet ve Derinlik Modülü I planı (iki sahnede ortak eski içerik) hâlâ primitive.
- Blender ile el yapımı modeller, LOD ve doku/normal map bu sürümde yok.
- Art Bible kararı (son palet, poligon bütçesi) kullanıcı onayına bağlı.
