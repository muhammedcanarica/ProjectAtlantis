# Project Atlantis — Görsel Stil Rehberi

> **27.11.2026:** Görsel dil GDD v1.0 §08 ile uyumlu ve geçerli. Çelişen konularda `docs/Project_Atlantis_GDD_v1.0.md` esas alınır.

Sürüm: 1.1 (V02, 27.11.2026; 1.0 = V01) · Kapsam: Coral Gardens prototipi · Durum: GDD/TDD'deki "görsel dil serbest alan" kapsamında yaratıcı öneri; son kalite onayı kullanıcıda.

> **03.12.2026 — Canlı sanat yönü (ATL-D06.0, kullanıcı kararı):** Kazı canlıları için bu rehberdeki "düşük poligon, düz renkli, doku yok, Blender yok, modeller kodla" kuralları **geçersizdir**. Canlılar Stylized 3D / mid poly üretilir: yuvarlak organik hatlar, smooth shading, UV ve 1K–2K doku (renk, normal; gerekirse pürüzlülük/ışıma), rig ve türe özgü animasyon. Üretim Blender 5.3 (Steam) ile, kaynak betikler ve .blend dosyaları `Art/Creatures/Source`, önizleme render'ları `Art/Creatures/Renders`, Unity çıktıları `Assets/Atlantis/Content/Creatures/<Tür>/`. Bütçe: küçük canlı 5.000–15.000 üçgen, büyük 15.000–40.000, büyüklerde LOD; gereksiz malzeme ve draw call yok. Çevre varlıkları şimdilik bu rehberin eski kurallarıyla kalır; ilkel şekil birleşimleri canlılar için nihai teslim değildir. Ayrıntı: GDD §00.1.

> **03.12.2026 — Karakterler (ATL-D06.0.1):** Oyuncu karakterleri, oksijen baloncuğu ve canlılar için esas belge `docs/Project_Atlantis_Art_Bible.md`tir.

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

## 9. Keşif alanları (V02)

İlke: önemli her keşif noktası uzaktan özgün bir siluet verir, tamamı ilk bakışta görünmez, yaklaştıkça katman katman açılır. Yönlendirme HUD'dan değil çevreden gelir (siluet, görüş hattı, ışık, enkaz izi).

- **Antik yapı kompleksi** (`Sites/RuinSite.cs`): güneyden yaklaşım. Teras + 12 m kapı (sağ lento yarısı kırılıp yanına düşmüş → asimetrik, uzaktan tanınır siluet), yanında 11 m cüppeli dev heykel ve kuma gömülü dev baş. Kapıdan bakınca sütunlu yol ve tavansız yuvarlak tapınak görünür; tablet ortadaki kürsüde. Batı/doğu çatılı geçitler karanlık glif odalarına açılır, kuzeydeki çökmüş duvar ikinci çıkıştır. Malzeme: yeşilimsi gri antik taş (`StoneAncient*`), yosun, çok sönük camgöbeği glifler (`GlyphDim`) — semboller kısa çizgi/yarım halka/nokta kümeleri, asla düz kare değil; az sayıda biyolüminesan anemon (`Biolume`); tek yumuşak camgöbeği nokta ışık tapınakta, iki sönük ışık odalarda; yavaş tortu partikülü. Neon yok.
- **Ticaret batığı** (`Sites/MerchantWreckSite.cs`): pruvası kayaya bindirmiş, iskeleye yatık, ana direği sola eğik ayakta (uzak siluet). Sancak yırtığı → kargo ambarı (sandık, varil, halat) → alçak alt bölüm → bölme arkasında gizli pruva köşesi; güverte kapağı ikinci çıkış; kıçta kaptan kamarası (masa, raf, kırık pencere, günlük). Sancaktan ~20 m enkaz izi. Balonlu yükler (heykel, bronz top) dışarıda, üstü açık.
- **Araştırma gemisi Meltem** (`Sites/ResearchVesselSite.cs`): mavi-beyaz-kırmızı boyalı çelik gövde, yüksek köprü, kırık anten, A-çerçeve ve kopmuş kablo, devrilmiş konteyner. Laboratuvarda yarım kalmış çalışma: glif çizimli kâğıtlar, incelenen taş parçası, kuzeybatıyı işaretleyen harita panosu; araştırma kaydı masada. Ticaret batığından renk, malzeme ve silüetle ayrılır.

- **Bölgeler** (`SeabedDetails.cs`):
  - Başlangıç: kamp ile tekne arasında renkli mercan başları ve yelpaze kümeleri, küçük kayalar ve tekneye uzanan doğal bir hat.
  - Gömü alanı: ortası açık kum; kenarlarda alçak kum tepecikleri, kabuklar ve seyrek yosun.
  - Batık izi: koyu enkaz parçaları.
  - Yosun geçişi (batı koridoru): 16 küme, 96 sap, 4,6–7,6 m boy; aralarda ≥3 m'lik yüzme koridoru var ve sınırlı görüş hissi verir.
  - Kalıntıların 40 m çevresi boş tutulur.
- **Canlılar:**
  - Balık sürüleri: 7 sürü, 159 balık. Küçük sarı-turuncu türler 0,33–0,39 m, orta boy mavi-beyazlar 0,66–0,80 m. Tabana 1,5–4 m yükseklikte, göz hizasında yüzerler. Çizim ve güncelleme 45 m'de kesilir.
  - Köpek balığı (gövde, yüzgeçler, salınan kuyruk) ve manta (geniş kanat, kanat çırpma) tanınabilir low-poly modeller.
- **Ekipman hissi:**
  - Sonar: ekranda dönen tarama çizgisi ve ping parlaması; temas, ekranda nokta olarak görünür.
  - Dedektör: ibre ve ekran parlaklığı sinyal gücünü izler.
  - Kazı: kürekte kepçe hareketi; pompada geri tepme ve namluya akan tortu; bitişte parıltı ve kum patlaması.
  - Balon: üç kademeli şişme; halatta gerilim ve sarkma; yüzeye çıkışta kabarcık patlaması.
  - Taşınan yük: yalnız modeli hafifçe salınır.
- **Ses:** su altı uğultusu, batıklarda seyrek gıcırtı, kalıntılarda alçak ve gizemli bir ton. Hepsi prosedürel ve kısık; bölge geçişleri yumuşak.

## 10. Bilinen sınırlar / sonraki adım

- Coral Gardens'ta köpek balığı ve manta artık modelli. Test_Traversal sahnesindeki canlılar, eski ilk tablet ve Derinlik Modülü I planı hâlâ primitive.
- Blender ile el yapımı modeller, LOD ve doku/normal map bu sürümde yok.
- Art Bible kararı (son palet, poligon bütçesi) kullanıcı onayına bağlı.
