# Project Atlantis | Technical Design Document v0.2

> **27.11.2026:** Yeni ana tasarım `docs/Project_Atlantis_GDD_v1.0.md` ve `docs/Project_Atlantis_TDD_v1.0.md`. Bu belge tarihsel referanstır; çelişen konularda v1.0 geçerlidir. Geçiş: `docs/ATL-D00_Gecis_Plani.md`.

24.11.2026 · Teknik tasarım taslağı · GDD v0.5 referansı

**Amaç:** Keşif, canlılarla bağ kurma ve ekipman geliştirme döngüsünü küçük, oynanabilir bir prototipten güvenilir bir co-op PC oyununa taşımak. Bu belge tasarım önerisidir; kod, build veya test sonucu değildir.

## 01 / Kapsam ve teknik kararlar

GDD v0.5'te kesinleşen kurallar: Atlantis inşa edilmez; oyuncu şehri keşfeder. Kaynaklar eşya ve geliştirmeye gider; canlılar mini oyunlarla kazanılır. Oyun tamamlanabilir bir finale sahiptir. 1–4 oyuncu, 22 saat ana oyun, sayısal denge, hikâye, donanım henüz tasarım hipotezidir. TDD bunları değiştirmez; farklılık gerekirse GDD değişikliği kullanıcı onayına sunulur.

| Karar | Öneri / doğrulama kapısı |
| --- | --- |
| Motor | Unity 6, C#, URP; M0'da kurulu 6000.6.5f1 ve paket uyumu kontrol edilir. Uyum yoksa desteklenen alternatif sürüm onaylanır. |
| Kontrol | Input System, CharacterController tabanlı kinematik yüzme; M1 hareket deneyi. |
| Co-op | Netcode for GameObjects (NGO) + Unity Transport; M3 iki oyuncu deneyi. Steam lobby/transport entegrasyonu ayrı uyum deneyi; internet bağlantısı garanti değildir. |
| İçerik | ScriptableObject tanımları, prefab ve elle tasarlanan sahneler. Oyun verisi ile görsel nesne ayrılır. |
| Kayıt | Sürümlü yerel JSON, host sahipli dünya dosyası; M2 yerel, M3 co-op testi. |
| UI / dil | uGUI + TextMeshPro, Input System UI, Localization paketi; M0 paket kilidi. TR/EN anahtarları. |
| Test | Unity Test Framework, EditMode/PlayMode, bağımsız Windows build ve manuel test. |

Paket sürümleri ve lisanslar M0'da doğrulanıp manifest ve packages-lock.json ile sabitlenir. Bu doküman belirli bir paket sürümünün çalıştığını iddia etmez. Prototipte Steam, DOTS/ECS, Addressables, özel fizik motoru, procedural open world, backend sunucusu, veritabanı, büyük üs, savaş ve host migration yoktur. Bunların hiçbiri varsayılan bir sonraki görev değildir.

## 02 / Mimari ve proje düzeni

KISS: Tek Unity projesi, özellik bazlı modüler yapı; mikroservis, global event bus ve her sınıf için interface yok. Oyun durumunun tek yazarı otorite katmanıdır. Singleplayer aynı komut ve doğrulama kurallarını yerel olarak çağırır. M3'te ağ adaptörü bu komutları host'a taşır; M1–M2'de NGO bağımlılığı gerekli değildir.

Akış: Input/UI → komut → yerel otorite (M2) veya host (M3) → doğrulama → oyun durumu → sunum ve kayıt. UI, animasyon, ses ve ağ görsel temsil katmanıdır; envanteri veya hikâye durumunu doğrudan değiştirmez.

| Modül | Sorumluluk |
| --- | --- |
| Core | ID, saat, oturum, başlangıç bileşimi, ortak sonuç tipleri. |
| Player | Girdi, yüzme, binek, oksijen, sağlık, etkileşim. |
| Exploration | Kaynak düğümü, bulgu, harita, sonar, bölge koşulları. |
| Creatures | Bağ, mini oyun oturumu, ekipman, hareket, görev. |
| Inventory | Çanta, kamp bankası, üretim, ekipman kademesi. |
| Persistence | Save DTO, doğrulama, migration, backup ve yükleme. |
| Presentation | HUD, öğretici, VFX, audio, localization. |
| Multiplayer | M3'te ağ komutları, replikasyon ve bağlantı. |

Önerilen klasörler: Assets/Atlantis/{Core,Player,Exploration,Creatures,Inventory,Persistence,Presentation,Multiplayer,Content,Scenes,Tests}; her özelliğin Runtime ve gerektiğinde Editor/Test alt klasörleri. Core ve saf oyun kuralları ayrı assembly definition; Unity bileşenleri bunlara bağımlı olabilir, ters yön yasak. İlk aşamada az sayıda asmdef; döngüsel bağımlılık yok. ScriptableObject runtime save olarak kullanılmaz; tanımlar salt okunur, değişen durum ayrı nesnelerdedir.

Bootstrap sahnesi oturum, ses ve kayıt servislerini kurar. Prototype_CoralGardens tek oynanış sahnesidir; Test_Traversal ve Test_Network ayrı deney sahneleri. M4 sonrası elle yerleştirilmiş bölgeler additive sahnelere ayrılabilir; önceden bölge streaming sistemi yazılmaz. Prefab referansları Inspector'da doğrulanır. GameObject isimleri kimlik değildir.

## 03 / Oyuncu, su altı ve risk

M1 hedefi: first-person kamera ile 3 eksenli yüzme. Yatay girdi kamera yatay yönüne göre, yüksel/alçal dünya Y eksenine göre; çapraz girdi normalize edilir. CharacterController çarpışma ve hareketi tek bileşenden uygular; dinamik Rigidbody aynı oyuncuda hareket otoritesi olmaz. Kamera yerel, hızlanma ve frenleme ayarlanabilir; kamera sarsıntısı kapatılabilir. Başlangıçta gerçekçi hidrodinamik ve akıntı simülasyonu yok. Girdi Update'te okunur, süre deltaTime ile; fizik sorguları ve otorite simülasyonu tanımlı saatle çalışır. M3'te host sabit simülasyon adımı (öneri 30 Hz) ve istemci görsel interpolasyonu ayrı tutulur.

| Parametre | GDD v0.5 başlangıç değeri |
| --- | --- |
| Yüzme / binek | 3 / 6 m/sn; P03 toleransı ±%10. |
| Oksijen | 120 kapasite; normal ve vatoz 1/sn, hızlı yüzme 1,5/sn. |
| İkmal | 20 birim/sn; ikmalde tüketim yok; %25 uyarı. |
| Derinlik | Dünya su seviyesi Y=0 referansı; derinlik max(0, -Y); başlangıç 30 m. |
| Sağlık | 100; oksijen sıfırda 10/sn; basınç sınırı aşımı 5 sn uyarıdan sonra 5/sn; birlikte toplanır. İkmal 20/sn sağlık. |
| Kurtarma | Co-op 15 sn pencere, 3 sn yardım; tek oyuncu veya süre sonunda güvenli dönüş. |

Oksijen ve sağlık float değerleri otoritede clamp edilir; uyarılar eşik geçişiyle tetiklenir, her karede ses çalmaz. Basınç sayacı güvenli derinliğe dönüşte sıfırlanır. Hızlı yüzme hızı ve kurtarmadan sonraki sağlık GDD'de yok; M1/M3 için öneri sırasıyla 4,5 m/sn ve 30 sağlık, kullanıcı onayı gerekir. M1 ikmal alanı üst üste binen collider'larda çift yenileme yapmaz. Pause singleplayer oyun saatini durdurur, co-op durdurmaz. Mini oyunlar güvenli noktada öğretilir; normal oyun saati ilerler.

Binek akışı: yaklaş → bağ ve eyer doğrula → boş koltuğu rezerve et → sürücü girdisini vatoz hareketine yönlendir → güvenli inme noktası sorgula → koltuğu serbest bırak. Başarısız inme talebi sürücüyü duvarın içine atmaz. Binek hızı ekipman verisinden gelir; yüzme kontrolü sürüşte devre dışı kalır. Bağlantı kopması ve güvenli dönüş koltuk rezervasyonunu temizler. Yüzme ve binek aynı anda uygulanmaz.

## 04 / Canlı hareketi, davranış ve mini oyunlar

Canlı tanımı: CreatureDefinition (tür ID, hız, dönüş, derinlik sınırı, ekipman yuvaları, yetenekler, görsel prefab). Runtime: CreatureState (benzersiz ID, sahip ID, bağ, ekipman, komut, görev, konum). Görsel prefab veri sahibi değildir. Yeteneği bileşen olarak ekle (MountAbility, SonarAbility); her tür için dev bir kalıtım ağacı yok. İlk prototip yalnızca vatoz ve köpek balığı.

| Durum | Geçiş / davranış |
| --- | --- |
| Wild / Observed | Yerel dolaşma → oyuncu gözlemi. |
| Bonding | Uygun menzil ve canlı rezervasyonu → mini oyun oturumu. |
| Bonded / Idle | Başarı → sahip atanır; bekleme veya komut. |
| Follow / MoveTo | Hedef noktaya yönel; engel ve görev menzili kontrolü. |
| Mounted / Working | Sürücü kontrolü veya yetenek; iptal/başarı ile dönüş. |
| Return / Recover | Son güvenli waypoint; zaman aşımında güvenli noktaya geri alma. |

3B navigasyon: M2'de elle yerleştirilen waypoint ağı ve açık sularda hedefe yönlenme, SphereCast ile engel kontrolü, yumuşak dönüş ve duruş mesafesi. Kara NavMesh'i serbest yüzme çözümü kabul edilmez. Kapalı mağaralarda giriş/çıkış waypoint zinciri; 3B voxel A* ancak mevcut yaklaşım testleri geçmezse araştırılır. 2 sn ilerlememe → yeniden yönel; üç başarısız deneme → görev iptal, güvenli dönüş ve UI mesajı (teknik başlangıç önerisi). Geçerli görev sırasında ışınlanma yok; son güvenli konuma geri alma sadece kurtarma durumudur. Karar tick'i başlangıçta 5 Hz, hareket her simülasyon adımı; uzak canlılar düşük tick. M4 öncesinde 3B rotalar ve dar geçit testleri yapılır.

Mini oyun sözleşmesi: otorite sessionId, oyuncu/canlı ID, aşama, başlangıç zamanı, timeout ve sonuç tutar. UI sadece girdi gönderir. Vatoz: üç paraziti güvenli hedeflere tıklayarak temizle; köpek balığı: üç doğru zamanlamalı besleme. Hedef 20–60 sn; başarısızlıktan sonra 10 sn bekleme, kaynak cezası yok. M2 tasarım hipotezi: 60 sn timeout; başarı için üç geçerli adım. Girdi aralıkları data asset'te ayarlanır. Host aynı canlıya iki oturum açmaz; tekrar eden/eskimiş girdiyi reddeder; başarısızlık, iptal, bağlantı kopması rezervasyonu çözer. Sesli mini oyunlar M5, görsel alternatif zorunlu. Başarılı bağ kalıcı, görev başına tekrar gerekmez.

Sonar: köpek balığına ekipman tak, komut ver; başlangıçta 40 m yarıçap, 8 sn cooldown. Tarama merkezinin canlı konumu olması önerilir; host hedef uygunluğu ve sahiplik kontrol eder. Sinyal yön/mesafe ve süreli UI işareti üretir, bulguyu otomatik toplamaz. Prototipte Tablet Mağarası sinyal kaynağı ilk taramaya kadar UI'da gizli. Sinyal görünürlüğü için 15 sn başlangıç önerisi; P04 toleransı ±1 sn. Canlı başına ekipman ve komut yetkisi doğrulanır.

M4 yardımcı otomasyon: yengeç maden düğümünden gerçek stok düşürür, kaplumbağa iki güvenli nokta arasında fiziksel rota izler; kasa 12 birim. Al/yükle/taşı/boşalt durumları, hedef doluysa bekle veya dön. Kaynak yaratılmaz; oyuncu yokken görev ilerleyebilir ama kapalı oyunda offline üretim yok (öneri). Benzersiz bulgu hiçbir otomasyon görevine verilmez. İlk limit oyuncu başına bir aktif yardımcı + bir binek (GDD hipotezi).

## 05 / Keşif, envanter ve dünya verisi

| Veri / tanım | Kalıcı durum / kural |
| --- | --- |
| ItemDefinition / RecipeDefinition | Sabit ID, malzeme miktarı, gerekli plan, çıktı, ekipman yuvası. |
| InventoryState | Oyuncunun harcanabilir kaynakları; kapasite 12 birim; ekipman ayrı. |
| CampBankState | Ortak bankalanmış kaynaklar; yalnızca güvenli kamp etkileşimi ile değişir. |
| ResourceNodeState | Sabit dünya ID, kalan stok, yenilenme zamanı ve sefer numarası. |
| DiscoveryState | Bulgu ID kümesi, planlar, rota kilitleri ve tamamlanan hedefler. |
| MapState | Bölge ve derinlik katmanı başına keşfedilen 25 m hücreler; kişisel işaretler (5). |

Tüm içerik ID'leri kalıcı, benzersiz ve sahne adından bağımsızdır. Editörde duplicate/missing ID, geçersiz tarif, prefab ve waypoint bağlantısı için doğrulama yapılır. Aynı sahne yeniden yüklenince ID değişmez. Runtime ortaya çıkan canlı ve çantalara host benzersiz ID atar; ağ nesne ID'si save anahtarı olarak kullanılmaz.

Kaynak toplama komutu: menzil ve alet doğrula → düğüm stoğu ve boş kapasite kontrolü → kabul edilen miktarı envantere ekle ve aynı işlemde stoktan düş. Çanta doluysa kaynak yok olmaz. Crafting: kamp menzili, plan ve önkoşul, tarif, kapasite kontrolü → kaynakları düş ve çıktıyı tek işlemde ver. Öneri: UI kişisel çanta veya kamp bankası ödeme kaynağını açık seçtirir; yetersiz kaynakta işlem iptal edilir. Ortak bankadan eşzamanlı harcama host tarafından sıraya alınır. Eyer ve sonar oyuncunun sahip olduğu uygun canlıya takılır; eski ekipmanı çıkarma işlemi çoğaltma üretmez. Modül I–VI tek kademe zinciri, bir önceki modülün üzerine yükseltilir. Tüm maliyetler ve oksijen/derinlik değerleri GDD §04–05'ten data asset'e aktarılır; kodda tekrar sabitlenmez.

Prototipte iki ayrı konum: Kristal Mağarası (açık kaynak noktası) ve Tablet Mağarası (sonarla keşfedilen bulgu). Kaynak garantisi: en az 5 hurda, 2 lif ve 2 kristal; 3 hurda + 2 lif eyer, 2 hurda + 2 kristal sonar. İlk tablette prototip biter; Modül I ve fazladan 4 hurda + 2 kristal prototip dışındaki Mercan Bahçeleri zincirine aittir. İlk kristal ücretsiz aletle çıkarılır. Ana rota rastgele drop gerektirmez.

Sefer, dalış ve keşif zinciri ayrı kavramlardır. Dünya yenilenmesi tam oyunda düğümün toplandığı sefer sona erdikten VE 10 dk geçtikten sonra gerçekleşir. Prototipte yenilenme kapalı. Öneri: sefer süresi kamp çıkışından hedef tamamlayıp dönüşe kadar; ara ikmal seferi bitirmez. Geçen süre aktif dünya saatiyle tutulur, kapalı oyunda ilerlemez. Bu yorum GDD onayına sunulur.

Harita için hücre anahtarı (regionId, depthLayer, x, z). Yalnız ziyaret edilen hücre açılır; hücre değişiminde olay üret, her kare tüm haritayı çizme. Sonar işareti geçici, keşfedilmiş hücre veya hikâye bulgusu değildir. Bulgu doğrulaması host'ta idempotent bir ID ekleme işlemi; ilk tablet ikinci kez ödül vermez. İpuçları günlükte localization anahtarıyla görünür.

Rota doğrulayıcısı ilk bölgede ikmal arası yürütülebilir yüzme rotasını 60 sn sınırıyla, diğer bölgelerde kapasitenin %70'iyle kontrol eder; kuş uçuşu mesafe tek başına yeterli değildir. M4 öncesi I–VI tarif/plan/alet/derinlik erişimi ve kaynak garantileri için otomatik veri grafiği testi + elle rota kontrolü. Harita dışına çıkma durumunda güvenli waypoint dönüşü. Bulgu ve bölge kilitleri için kritik yol döngüsü oluşmamalı.

## 06 / Kayıt, kayıp ve geri yükleme

Yerel disk save, Application.persistentDataPath altında dünya ID'sine bağlı tek dosya seti. Önerilen şema: schemaVersion, contentVersion, worldId, saveSequence, worldClock, discovery/map, campBank, nodeStates, playerStates, creatureStates, recoveryBags. Oyuncu kaydı: stablePlayerId, checkpointId, kişisel envanter, ekipman, bağ/izin, sağlık ve oksijen snapshot'ı. Konumun yeniden yüklenmesi son güvenli checkpoint üzerinden yapılır; sağlık/oksijen yükleme davranışı M2'de belirlenir (öneri: güvenli noktada tam ikmal). Mini oyun, sürüş ve devam eden görev oturumları kaydedilmiş kalıcı ödüle dönüşmez; yeniden yüklemede iptal/idle durumuna gelir.

Save tetikleyicileri: güvenli ikmal/checkpoint, tamamlanan bulgu/bağ/crafting/bölge açılışı, 120 sn autosave, güvenli noktada manuel save ve kontrollü çıkış. Birden fazla tetik tek yazıcı üzerinden sıraya alınır; aynı atomik durum snapshot'ı alınır. Unity nesneleri worker thread'e taşınmaz. Disk yazımı geçici dosya → doğrulama → aynı dizinde güvenli replace/rename → önceki geçerli dosyayı backup olarak saklama. Çökme ortasında yarım dosya asıl kayıt sayılmaz. Yüklemede şema, ID, miktar ve referanslar doğrulanır; asıl kayıt bozuksa backup denenir, kullanıcıya bilgi verilir. İkisi de bozuksa sessizce üzerine yazılmaz. Eski şema için açık migration; daha yeni sürüm okunamıyorsa dosya korunur.

Önerilen kayıp uygulaması: oyuncu çantasındaki son ikmalden sonra kazanılan harcanmamış kaynakları ayrı sayaçla izle; crafting önce bu kaynaktan harcar (belirgin tüketim sırası). Başarısızlık işlemi tek kez gerçekleşir: düşecek miktarı çantadan çıkar, benzersiz recoveryBag oluştur, oyuncuyu checkpoint'e taşı. Önceden bankalanan kaynak, bulgu ve ekipman korunur. Çanta 10 dk aktif dünya saatiyle erişilebilir; prototipte süre dolsa da kaybolmaz. Erişilemeyen koordinat güvenli noktaya taşınır. Kurtarma çantasından alırken miktarı atomik azalt; kısmi alım mümkün. Reload kayıp olayını ikinci kez uygulamaz. Bu tüketim sırası ve çanta mülkiyeti (öneri: yalnız sahibi alır) M2/M3 onay konusu.

Co-op'ta host dünya ve katılan oyuncu kayıtlarının tek yazarıdır. İstemci diskindeki envanter başka host dünyasına aktarılmaz. M3'te stablePlayerId için test kimliği, Steam entegrasyonunda doğrulanmış platform kimliği kullanılır; bağlantıdaki geçici clientId ile eşitlenmez. Normal host çıkışı önce yeni komutları durdurur, tamamlanmış işlemleri kaydeder, sonra oturumu kapatır. Ani çökmede son başarılı save'e kadar geri alma mümkündür; sıfır veri kaybı garantisi verilmez. Save başarısızsa UI hata gösterir, kontrollü çıkışta tekrar deneme sunulur.

## 07 / Multiplayer ve ağ protokolü

M3 risk deneyi M2'deki aynı prototip akışının iki oyuncuyla çalışmasıdır. Önce localhost/LAN ve iki ayrı build, sonra uzak bağlantı. Host otoritesi: konum/etkileşim doğrulaması, oksijen/hasar, bağ, envanter, kaynak stoku, görev, binek, hikâye ve save. Client yalnız kendi girdisini ve komutunu gönderir; doğrudan ödül veya kaynak miktarı belirleyemez. Host güvenilir kabul edilir; rekabetçi anti-cheat kapsam dışı.

| Veri / olay | Ağ yaklaşımı |
| --- | --- |
| Oyuncu ve aktif canlı hareketi | Otorite snapshot'ı; başlangıç 15–20 Hz gönderim, görsel interpolasyon; input ve simülasyon 30 Hz önerisi. |
| Binek/koltuk, görev, ekipman | Durum değişimi güvenilir mesaj / NetworkVariable; ID ve sıra kontrolü. |
| Kaynak, crafting, mini oyun | Güvenilir komut ve sonuç, requestId ile tekrar işlem engeli; host atomik işlem. |
| Harita, bulgu, kilit | Yeni keşif delta'sı, geç katılana mevcut durum snapshot'ı. |
| Kişisel envanter/işaret | Sahibine gereken veri; paylaşım tercihi host'ta doğrulanır. |
| Ses/VFX | Onaylanan olaydan yerel oynatım; sürekli efekt verisi gönderilmez. |

Statik mercan, kaya, mağara ve enkaz ağ nesnesi değildir. Ortak sahne aynı içerik sürümüyle yüklenir; değişen kaynak düğümü ID + stok ile eşlenir. Aktif oyuncu ve etkileşimli canlılar network prefab olabilir. Her kaynak veya dekor için NetworkObject kullanma. Geç katılımda build/protokol ve içerik sürümü kontrolü → scene hazır → başlangıç snapshot (dünya/kişisel kayıt) → snapshot sıra numarasından sonraki delta'lar → oyuncuyu aç. Büyük snapshot parçalara ayrılabilir; ancak ilk prototipte sıkıştırma veya özel transport yazılmaz.

Komut doğrulaması: gönderen kimlik, canlı izinleri, mevcut durum, mesafe, cooldown, kaynak ve kapasite. Geçersiz komut yan etkisiz reddedilir; UI gerekçe alır. Bir istemcinin tekrar gönderdiği requestId aynı oturumda önceki sonucu döndürür. Yeniden bağlantı sonrası client, güncel snapshot alır; eski oturum komutları yeniden çalıştırılmaz. Oyuncu ayrıldığında koltuk ve mini oyun rezervasyonu çözülür, aktif canlı güvenli noktaya döner; kişisel ilerleme kaybolmaz. Kurtarma etkileşiminde yardım eden oyuncu menzili ve süre host'ta kontrol edilir; iki yardım aynı sonucu iki kez vermez. Tek oyuncu tüm ana görevleri bitirebilir.

M3 ağ testi önerisi: 0/80/150 ms RTT, %0/%1/%3 paket kaybı; iki oyuncuda aynı kaynak, aynı canlı, eşzamanlı üretim, geç katılma, ayrılma/yeniden katılma, host kontrollü çıkışı ve yeniden açılış. Hedef: 0 kaynak kopyası, 0 kalıcı bulgu kaybı, yeniden bağlanma sonrası eşit dünya durumu. Hareket hissi M3'te ölçülür; client prediction ancak gecikme kabul edilemezse eklenir. Dört oyuncu M4 ölçümüne, tamamı M6 kabulüne dahil. Steam lobby yalnız keşif/oturum bulma işidir; NAT/relay/transport, kimlik, davet ve lisans koşulları ayrı deneyde doğrulanmalıdır. M3 sonucuna göre online kapsamı onaylanır veya yeniden planlanır.

## 08 / Görsel, ses, UI ve içerik üretimi

Uygulanan görsel dil (V01): `docs/GorselStil.md`. URP başlangıcı: tek kamera, su altı sis/renk geçişi, sade ışık ve stilize shader; gerçek hacimsel okyanus ve karmaşık caustics başlangıç zorunluluğu değil. Sis görüş mesafesini ve atmosferi destekler; uzak geometri culling ile ayrıca elenir. Şeffaf denizanası/partikül overdraw ölçülür. M1 placeholder mesh, M4 temsilî üretim kalitesi; Art Bible hazırlanmadığından renk paleti, poligon ve texture bütçesi geçici.

Blender → FBX → Unity prefab: metre ölçeği (1 Unity unit = 1 m), tutarlı ileri yön, pivot ve rig; malzeme isimleri, animasyon klipleri ve LOD'lar kayıt altında. Vatoz yüzme ve binme, köpek balığı yüzme/dönüş animasyonu ilk iki canlı için gerekli. Collider basit şekillerden; görsel mesh karmaşıksa convex veya bileşik primitive, dinamik detaylı MeshCollider varsayılan değil. Lisans kaynağı, üretici ve kullanım hakkı content registry'de tutulur. Asset ve ses üretiminde final kalite onayını insan verir.

UI Input Action Maps: Gameplay, CreatureMiniGame, UI. GDD §08 varsayılan klavye/gamepad eşleştirmeleri başlangıçtır. Menü açılınca gameplay girdisi tüketilmez; Esc/B geri ile pause davranışı ayrılır. HUD oksijen, sağlık, derinlik, alet, canlı ve sinyal; kritik bilgi renk/ses tek başına verilmez. FOV, hassasiyet, rebinding, titreşim, kamera sarsıntısı ve altyazı için ayarlar. Öğretici tamamlanmış eylemleri dinler; skip gerçek mekanik başarı olarak sayılmaz. TR/EN string tabloları, eksik anahtar testi, uzun metin ve gamepad fokus testi. Ses mixer: müzik, efekt, ortam, UI; kritik uyarının görsel alternatifi. GDD'de seslendirme planlanmıyor.

## 09 / Performans ve optimizasyon planı

Önce ölç, sonra optimize et. M1/M2'de Profiler ve Frame Debugger ile temel maliyetleri kaydet. M4/M6'da Development build profiler teşhisi ile normal release build FPS kabulü ayrı koşullardır. CPU/GPU frametime, GC allocation, draw calls, render/physics, AI tick, bellek ve ağ trafik ölçülür. Editor FPS release sonucu sayılmaz.

| Hedef / yöntem | Başlangıç bütçesi veya koşul |
| --- | --- |
| Minimum donanım | GDD §08: i5-8400/R5 2600, GTX 1050 Ti/RX 570 4 GB, 8 GB RAM; 1080p düşük, ort. 30 FPS, %1 low 24. |
| Önerilen donanım | i5-10400/R5 3600, GTX 1660 Super/RX 5600 XT 6 GB, 16 GB RAM; 1080p orta, ort. 60 FPS, %1 low 45. |
| Frametime | 30 FPS yaklaşık 33,3 ms; 60 FPS yaklaşık 16,7 ms. CPU ve GPU süreleri ayrı izlenir, toplanarak FPS tahmini yapılmaz. |
| Bellek | Öneri minimum cihazda süreç resident belleği 4 GB altı, VRAM 3 GB altı; M4 ölçümle revize. |
| Aktif canlı | M2 test: 2 görev canlısı + 20 dekoratif balık; M4 stres: 4 oyuncu, 8 aktif yardımcı/binek + 40 dekoratif balık (teknik test yükü, içerik sözü değil). |
| GC | Sabit oynanışta çekirdek sistemlerin kare başı yönetilen allocation hedefi 0 B; UI/özel olaylar ayrı ölçülür. |

Teknik araçlar: görünmeyen uzak prefablar için frustum/distance culling, tekrarlanan dekorlarda GPU instancing (aynı mesh/material, frame debugger doğrulaması), LOD, basit collider, AI mesafe bazlı tick, sık oluşturulan nesneler için pooling (profil gerekçesiyle). Dekor balıkları görev AI ve network nesnesi taşımaz. Kaynak ve keşif noktaları yakındaki hücre veya sahne üzerinden sorgulanır; bütün dünya her kare taranmaz. Batching için bütün haritayı tek mesh yapma; gerekiyorsa görünürlük bölgelerine böl. Gölge, transparan yüzey, partikül ve ışık sayısı kalite profilleriyle yönetilir. Addressables/Jobs/Burst/DOTS yalnız ölçülen darboğaz ve basit yöntemlerin yetmemesi durumunda değerlendirilir.

M4/M6 protokolü: her donanım sınıfında 1080p belirtilen kalite ayarıyla aynı temsilî yoğun rotada 10 dk, üç koşu; singleplayer ve 4 oyunculu (1 host + 3 client) tüm makinelerde ayrı ölçüm. İlk yükleme/warm-up ayrı raporlanır; rota içi takılmalar dahil. Ortalama FPS = toplam kare / toplam süre; %1 low için en yavaş %1 frame sürelerinin ortalamasının tersi kullanılır, yöntem raporda sabitlenir. VSync/FPS cap durumu, çözünürlük, sürücü, commit, build ayarı ve donanım kaydedilir. Üç koşunun hepsi eşikleri geçmeli. Uygun cihaz veya 4 oyuncu yoksa NOT_RUN; minimum donanım doğrulanmadan Steam gereksinimi ilan edilmez. Kullanıcının geliştirme cihazı tek başına hedef sınıfları doğrulamaz.

## 10 / Doğrulama matrisi ve test stratejisi

EditMode: saf kurallar ve veri doğrulama; PlayMode: gerçek sahne, input, collision, canlı ve kayıt entegrasyonu; standalone build: Editor dışı uçtan uca akış, ağ ve performans. Testler izole geçici save kullanır, gerçek kullanıcı kayıtlarına yazmaz. Rastgele davranış testinde seed sabitlenir. Test zamanlaması oyun saatiyle ölçülür; yapay hızlandırılmış test, gerçek zamanlı kabul testinin yerine geçmez.

| GDD kriteri | Teknik doğrulama / gereken kanıt |
| --- | --- |
| P01 | PlayMode + build: 5/5 üç eksen, engel, 120 sn ±2 sn oksijen, 20/sn ikmal. Sprint ve %25 uyarı ayrı test. |
| P02 | EditMode atomik crafting/kapasite; 5/5 temiz başlangıçta rotadan 5 hurda, 2 lif, 2 kristal; eyer+sonar; yetersiz malzeme yan etkisiz. |
| P03 | PlayMode 5/5 bağ, eyer, bin/in; düz rotada 3 ve 6 m/sn ±%10. Başarısız mini oyun ve 10 sn tekrar beklemesi. |
| P04 | 5/5 köpek balığı bağ, ekipman ve komut/iptal; 40 m menzil sınırı, 8 sn cooldown ±1 sn. Engelli rota ve tekrar istek. |
| P05 | 5/5 sinyal yönü, mesafe ve derinlik; Tablet Mağarası keşfedilene dek gizli; Kristal Mağarası bağımsız erişilebilir. |
| P06 | 3/3 kapat/aç: tablet, bağ, ekipman korunur; yeniden alma ödül vermez. Bozuk save, backup ve eski şema ayrıca. |
| P07 | Oksijen ve 30 m ötesi ayrı 3/3 güvenli dönüş; basınç uyarısı, kalıcı bulgu ve çanta tekliği; ayrı test sahnesi. |
| P08 | Klavye/fare ve fiziksel gamepad ile tüm prototip ve menüler; cihaz değişimi ve fokus. Donanım yoksa NOT_RUN. |
| P09 | 6 yeni insan oyuncu; 5/6 yardım almadan bitirir, medyan 15–20 dk, en az 4/6 5'li Likert'te 4–5 verir. Bot/AI testi yerine geçmez. |

P09 ek GDD hedefleri: medyan boş yüzme toplam sürenin en çok %25'i, en az 5/6 oyuncu sonraki hedefi doğru ifade eder. Gönüllülerden izinle anonim süre/başarısızlık/verbal geri bildirim alınır; test dışında kişisel veri toplanmaz. P01–P08 teknik kanıtları başarılı olsa da P09 başarısızsa prototip eğlenceli ilan edilmez.

M3 ilave regresyon: 2 oyuncu aynı düğüm/çanta/tezgâh/canlı, aynı anda binme, host/client mini oyun, yetkisiz komut, geç katılım, kaydedip yeniden açma, kopuşta görev/koltuk temizliği ve kurtarma. En az üç bağımsız koşuda kritik ilerleme kaybı/çoğaltma olmamalı (öneri). M4 veri doğrulama I–VI zinciri, yardımcı otomasyon stok korunumu, temsilî yoğun rota; M6 dört oyuncu ve dil/performans matrisi.

Rapor formatı: görev ID, commit SHA, Unity/paket sürümleri, build konumu/kimliği, test ortamı, beklenen/gerçek, PASS / FAIL / NOT_RUN, log ve tekrarlanabilir adımlar. FAIL açık hata; NOT_RUN hiç yapılmamış/engelli test. CI başarılı olması manuel oynanışın başarı kanıtı değildir. Yapay zekâ testleri çalıştırmadıysa çalıştırmış gibi rapor vermez.

## 11 / Üretim aşamaları ve bağımlılıklar

Aşağıdaki iş sırası GDD v0.5 M0–M6 planını teknik görev kümelerine dönüştürür. Aşamalar takvimle değil, bağımlılıklar ve doğrulanmış çıkış koşullarıyla yönetilir. Jira kaydı henüz oluşturulmamıştır.

| Aşama | Teknik işler ve çıkış kapısı |
| --- | --- |
| M0 | Motor/paket kilidi, repo, sahne ve test iskeleti; clean clone açılır, boş build çalışır; TDD kararları onaylanır. |
| M1 | Kamera, yüzme, collision, oksijen, ikmal, risk ve minimal HUD. P01 ve P07 temel akış. |
| M2 | Kaynak, crafting, vatoz, köpek balığı, sonar, harita, ilk tablet, save, tutorial; 15–20 dk prototip. P01–P09 değerlendirilir. |
| M3 | NGO/transport entegrasyonu, 2 oyunculu ortak dünya, yeniden bağlantı, sahiplik/save ve ağ stres testi. Co-op karar kapısı. |
| M4 | Cilalı bölge, iki keşif zinciri, yengeç/kaplumbağa otomasyon temeli, I–VI erişim/maliyet kontrolü M4 başlamadan; temsilî performans testi. |
| M5 | Onaylı bölge, canlı, hikâye ve içerik; data doğrulama, additive sahne gerekirse; final tamamlanır. |
| M6 | Dört oyuncu, minimum/önerilen cihaz, TR/EN, erişilebilirlik, save migration, Steam entegrasyonu ve demo/sürüm QA. |

Bağımlılıkları karşılanan, çakışmayan işler Claude ve Codex ile paralel yürütülebilir. Önce oynanabilir minimum kapsam; gereksiz altyapı ve dokümantasyon işleri ertelenir. M4’te kapsam, gerçek üretim ve test sonuçlarına göre değerlendirilir. M2 sonucunda oynanış yeterli değilse M3'e geçmeden düzelt; M3 başarısızsa multiplayer kapsamını yeniden değerlendir. 22 saat içeriği prototip onaylamadan üretme.

### İlk teknik görev taslağı (Jira öncesi)

| ID / aşama | İş | Bağımlılık / bitiş kanıtı |
| --- | --- | --- |
| ATL-T01 / M0 | Unity, URP, repo, paket kilidi | Clean clone + boş build + temel test. |
| ATL-T02 / M1 | Input, kamera, yüzme | T01; üç eksen ve çarpışma test. |
| ATL-T03 / M1 | Oksijen, ikmal, basınç, sağlık | T02; P01/P07 teknik test. |
| ATL-T04 / M2 | Kaynak, çanta, kamp tezgâhı | T03; P02 işlem testleri. |
| ATL-T05 / M2 | Vatoz bağ, waypoint, eyer, binek | T04; P03. |
| ATL-T06 / M2 | Köpek balığı bağ, sonar ve komut | T04/T05 ortak canlı temeli; P04. |
| ATL-T07 / M2 | İki mağara, harita, tablet ve günlük | T06; P05. |
| ATL-T08 / M2 | Checkpoint, save, backup, çanta | T03/T04/T07; P06/P07. |
| ATL-T09 / M2 | Tutorial, UI, gamepad, iki sefer | T05–T08; P08 ve uçtan uca build. |
| ATL-T10 / M2 | 6 oyuncu playtest ve düzeltme | T09; P09 raporu. |
| ATL-T11 / M3 | İki oyuncu ağ riski | T10 ve tasarım onayı; M3 kabul. |

Her görev gerektiğinde küçük PR'lara bölünür; ID'ler taslaktır. T08 geç uygulanacak olsa da T03/T04'te checkpoint ve durum değişikliği kuralları test edilebilir saf veri halinde tutulur; save dosyası yazımı daha sonra eklenir.

## 12 / Claude, Codex, GitHub ve Second Brain

Tek güncel çalışma klasörü: öneri C:/SecondBrain/Projeler/ProjectAtlantis; gerçek yol M0'da doğrulanır, mevcut klasörler silinmez veya üzerine yazılmaz. Repo özel (öneri), GitHub main korumalı; Assets, Packages, ProjectSettings ve .meta dosyaları izlenir. Visible Meta Files ve Force Text; Library, Temp, Logs, Obj, Build(s), yerel IDE dosyaları ve sırlar dışarıda. Büyük binary asset için Git LFS kararı dosya boyutu ve kotaya göre. Paket kilidi ve ProjectVersion.txt commit edilir. CI mümkünse lisanslı Unity runner ile; çalışmazsa yerel test log'u ve NOT_RUN.

Claude teknik plan ve bağımsız review; Codex küçük uygulama ve test görevleri; kullanıcı tasarım, manuel oynanış ve merge onayında son karar sahibi. Roller sabit zorunluluk değil. Mevcut Claude–Codex köprüsü ve Second Brain talimatları varsa güncel kuralları önce oku; araçların yetkisi veya başarı durumu varsayılmaz. Bir görev için tek yazan ajan; reviewer/researcher salt okunur; paralel işler yalnız dosya ve bağımlılıkları çakışmıyorsa. Birleşik sahne/prefab düzenlemelerinde aynı dosya kilitlenir. Her görevin kapsam dışı dosyaları, test komutları, kabul kriteri ve geri dönüş planı yazılır.

Akış: GDD/TDD oku → Jira kabul kriteri → git status ve güncel branch → küçük değişiklik → ilgili test + regresyon → PR → bağımsız review → düzeltme → kullanıcı manuel kabulü gerekiyorsa bekle → squash merge → Jira/Second Brain güncelle. Gerçek merge ve test sonucu doğrulanmadan görev tamamlanmış sayılmaz. Araç yoksa yapılan/yapılamayan işlemler ayrı bildirilir. Yeni bağımlılık, kapsam genişlemesi veya kayıplı değişiklikte kullanıcı onayı. API anahtarları/kişisel dosyalar commit edilmez.

Ortak hafıza: repo docs/GDD.md ve docs/TDD.md sürümlü tasarım kaynakları; kök AGENTS.md ortak teknik ve test kuralları, CLAUDE.md gerekli yönlendirme. Second Brain'de proje indeksine güncel dosya yolu, son commit, onaylı karar, açık risk ve test kanıtı bağlantısı yazılır. Aynı bilgiyi her oturumda yeniden kaydetme; mevcut karar notunu gerektiğinde yerinde güncelle. Tasarım belgesinin kopyası yerine repo referansı tercih edilir. GDD/TDD uyuşmazlığında uygulamayı durdurup karar sor; onaysız değişiklik yapma.

Worktree ve disk: varsayılan tek ana çalışma klasörü. Geçici worktree yalnız izolasyon gerçekten gerekli olduğunda, ayrı Unity Library maliyeti ve boş disk kontrol edilerek. Merge sonrası git status, commit ve kanıtlar doğrulanmadan worktree, branch, proje veya cache silinmez. Başkasının değişikliği temizlenmez. Üretilen build/log kanıtları gerekli olduğu kadar saklanır; aktif build, son doğrulama ve release kanıtı korunur. Vault'a build, ham log yığını veya Library kopyalanmaz.

## 13 / Açık teknik kararlar ve kaynaklar

| Açık karar | Sahibi / kapı |
| --- | --- |
| Unity/paket sürümleri, repo adı ve proje yolu | M0; kurulu ortam ve clean build doğrulaması. |
| Input hissi, sprint hızı, binek kamera, mini oyun süreleri | M1–M2; kullanıcı ve P01–P04. |
| Sonar tarama merkezi, sinyal süresi, sefer zamanlaması | M2; tasarım ve oynanış onayı. |
| Kayıpta tüketim sırası, çanta sahipliği, yükleme sağlık durumu | M2; GDD davranışıyla uyum onayı. |
| Host tick, ağ modeli, reconnect kimliği ve uzak bağlantı | M3; iki oyunculu spike. |
| Canlı kurtarma davranışı, nav algoritması, performans bütçesi | M2/M4; profil ve rota testi. |
| İçerik üretim bütçesi, Art Bible, tam oyun kapsamı | M4; kullanıcı, gerçek üretim hızı ve GDD. |
| Steam, donanım eşikleri ve yayınlama | M6; gerçek build, lisans/dağıtım ve cihaz testleri. |

Kaynak belgeler: Project Atlantis GDD v0.5 (24.11.2026), özellikle §03–§11; Project Atlantis TDD Hazırlık ve Süreç Notları (24.11.2026). Bu TDD'nin mimari tercihleri, sınıf isimleri, tick oranları, ek denge ve performans bütçeleri teknik önerilerdir; kaynak belgelerde onaylanmış gerçekler veya ölçüm sonucu değildir. GDD'deki tüm açık ürün kararları açık kalır.

**v0.2 çıkış durumu:** TDD taslağı hazır; motor/paket uyumu, repo, kod, build, playtest, ağ ve donanım testleri henüz yapılmadı. Bir sonraki tasarım teslimi Art Bible; M0 uygulamasına geçmeden kritik teknik kararlar ve kapsam onaylanır.

## 14 / Kurtarma ekonomisi (P1–P4, yeni tasarım yönü)

Yeni yön (Project_Atlantis_Yeni_Oyun_Tasarimi.md, 26.11.2026): co-op artımlı kurtarma simülasyonu; döngü Bul → Kurtar → Taşı → Sat → Para kazan → Ekipman geliştir → Tekrar dal. Eski sistemler silinmez; bu bölüm onlarla çeliştiğinde yeni yön geçerlidir.

**Durum (26.11.2026):** P1/P2 (ganimet verisi, envanter/taşıma/ortak taşıma/kaldırma balonu) kapandı: EditMode 189/189, PlayMode 129/129, Windows build ve izole smoke PASS, kullanıcı manuel testi PASS; gerçek ağ üzerinden multiplayer NOT_RUN. P3/P4 bu bölümdeki kurallarla eklendi.

Otorite: `SalvageWorld` sahne sahibidir ve iki tek yazıcıyı tutar: `SalvageAuthority` (nesne durumu, playerId anahtarlı) ve `OperationEconomy` (bakiye, kargo, yükseltme seviyeleri). Yerel oyun bunları doğrudan çağırır; ağ adaptörü aynı çağrıları host'ta çalıştırır, client yalnız istek gönderir ve sonucu yansıtır. Ağ paketi henüz yoktur.

| Kural | Uygulama |
| --- | --- |
| Ortak bakiye | Operasyon başına tek bakiye, başlangıç 0, negatif olamaz. Para yalnız satışla girer, yalnız mağaza alımıyla çıkar. |
| Teslim ≠ satış | Teslim bölgesi yükü bir kez kargoya koyar (para yok). Satış terminali kargoyu tek tek veya topluca satar; satılan kayıt kargodan çıkar, tekrar satılamaz. |
| Hikâye eşyası | Kargoda saklanır, hiçbir yoldan satılamaz, yeniden doğmaz. |
| Küçük ganimet | Sikke/hurda çantadan, sonra kamp bankasından ganimet taban değeriyle satılır. |
| Yükseltme | Ekip geneli seviye (seviye 1 = başlangıç). Yalnız bir sonraki seviye alınabilir; aynı seviye tekrar alınamaz; isteğe bağlı başka yükseltme şartı. Alınan seviye tüm dalgıçlara uygulanır. |
| Tekrarlanan istek | İstekler hedefini adlandırır (kargo kimliği, hedef seviye); tekrar gelen istek ikinci kez ödeme/ücret üretmez. |
| Yeniden doğma | Belirli noktalarda nokta başına tek sıradan ganimet; önceki nesne dünyadan çıkınca 120 sn sayaç, 25 m içinde dalgıç varken doğmaz. Nesil ve kalan süre kayda yazılır; yeniden yükleme sayacı sıfırlamaz, nesneyi çoğaltmaz. |
| Kayıt | `SaveData.economy` opsiyonel blok (şema 2 korunur). Blok yoksa eski kayıttır: bakiye 0, teslim edilmiş nesneler satılmamış kargo olur. Doğrulayıcı bilinmeyen tanım/yükseltme/nokta, negatif bakiye ve aşırı seviyeyi reddeder; çanta/oksijen beklenen değeri tarif + mağaza seviyelerinin en büyüğüdür. |

Başlangıç fiyatları (prototip, Inspector'dan değişir): Taşıma 50/100/200 kg (0/200/750), Kaldırma balonu 150/500/1000 kg (0/350/1250), Palet II hız x1,25 (250), Oksijen tüpü II 160 sn (300), Envanter II 24 yuva (200). Oksijen ve çanta seviye 1 değerleri mevcut başlangıçla aynıdır (120 sn, 12); tezgâhtaki Çanta genişletme (20) ve Derinlik modülü I (180 sn) korunur, uygulanan değer her zaman en büyüğüdür.

**P3/P4 kapanışı (26.11.2026):** kullanıcı manuel testi PASS; EditMode 209/209, PlayMode 136/136 (Salvage 15/15), Windows build ve izole smoke PASS; gerçek ağ multiplayer NOT_RUN. Commitler 464b648, 321259f, 0fd5e4e push edildi.

## 15 / Keşif, sonar ve Atlantis ipuçları (P5)

Döngü: Tara → Sinyal bul → Konuma git → Batığı keşfet → Ganimetleri kurtar → Sat → Ekipman geliştir → Yeni ipucunu takip et. Eski köpek balığı sonarı (SonarSignal, mağara keşfi, tablet bulgusu) korunur; yeni el sonarı ayrı ve ekip geneli sistemdir. Aynı tuş (sağ fare / LT) ikisini birlikte tetikler.

Otorite: `SalvageWorld` üçüncü tek yazıcıyı tutar: `ExpeditionState` (keşif noktası durumu, bulunan ipuçları, kazı ilerlemesi). Keşif ve hikâye ilerlemesi operasyon için ortaktır; bir ipucunu ikinci dalgıcın da alması `AlreadyDone` döner, ikinci ilerleme olmaz.

| Kural | Uygulama |
| --- | --- |
| Keşif noktası | `PointOfInterestDefinition` (kimlik, ad, tür: ganimet alanı/batık/gömülü hazine/antik kalıntı, gerekli ipucu, başlangıçta görünür mü, isteğe bağlı ekipman şartı). Sahnedeki `PointOfInterest` konum ve keşif yarıçapını verir; çocukları içerdiği ganimet, kazı ve ipucudur. Durum: Bilinmiyor → Konum tespit edildi → Keşfedildi → Tamamlandı. |
| Harita | Yalnız konumu tespit edilen noktalar işaretlenir. Başlangıçta yalnız kamp önü ganimet alanı görünür. |
| El sonarı | Sonar I/II/III 40/100/200 m (0/400/1200). 3 sn bekleme, menü açıkken tarama yok. Yalnız kilidi açık ve tamamlanmamış noktalar; yaklaşık yön, mesafe, yükseklik farkı ve 5 kademeli güç. İçerik ve değer gösterilmez; ad yalnız keşiften veya ipucundan sonra. Görsel nabız + üretilmiş ses. |
| Metal dedektörü | Pasif, başlangıçta sahip olunur (8 m; II 16 m, 300). En yakın kazılmamış yığına göre güç ve bip sıklığı artar; 2,5 m (veya menzilin %20'si) içinde yer belirlenir. |
| Kazı | Belirlenen yığında her E bir kazı hamlesi: El küreği 1, Kum pompası 3 (250). Gerekli iş dolunca kazı bir kez tamamlanır, gizli ganimet/ipucu görünür. Kazı ilerlemesi kaydedilir. |
| İpucu | `ClueDefinition` (kimlik, başlık, açıklama, gerekli ipuçları, açtığı noktalar). Bulunduğu nokta sahnedeki `PointOfInterest.clue` alanıdır. Hikâye eşyası çantaya girmez: satılamaz, ölümde düşmez, yeniden doğmaz, tek sefer ilerletir. |
| İlk zincir | Kaptanın günlüğü (Eski ticaret gemisi) → Kayıp araştırma gemisi konumu; Araştırma kaydı → Çökmüş sütunlar konumu; Antik tablet (sütunlarda gömülü) → zincir tamam. |
| Ganimet | Batık: sikke, hurda, sandık, ağır gemi parçası (120 kg, ortak taşıma veya Taşıma III), antik heykel (Balon II). Gömü alanı: paslı metal, eski sikke, antik yüzük, küçük sandık, antik seramik. Hepsi sabit ve tek seferlik; yenilenebilir ganimet yalnız spawn noktalarıdır. |
| Kayıt | `SaveData.expedition` ve `SaveData.salvagePositions` opsiyonel (şema 2). Yoksa eski kayıt: başlangıç haritası. Yükleme ipucu zincirini sırayla yeniden oynatır; sırası atlanmış ipucu veya kilitli nokta durumu yok sayılır. Taşınıp bırakılan sabit ganimet konumu kaydedilir ve yüklemede oradan zemine oturur (yüzeydeki balonlu yük de oradan batar). |

### Gerçek multiplayer için teknik öneri (uygulanmadı)

- Paket: Netcode for GameObjects + Unity Transport (Unity 6 ile resmi, host otoritesi ve RPC modeli mevcut mimariye uyuyor). Steam için daha sonra Steam transport/relay denemesi.
- Host, `SalvageWorld` nesnesinin tek sahibidir. `SalvageAuthority`, `OperationEconomy` ve `ExpeditionState` yalnız host'ta yazılır. Client çağrıları `ServerRpc` olur: TryCollect/TryGrab/Release/TryAttachBalloon (playerId = NGO clientId), TrySell/SellAll/TrySellResource/TryPurchase, TryLocate/TryDiscover/TryFindClue/TryDig. İstekler hedefini adlandırdığı için tekrar gelen RPC ikinci etki üretmez; yine de requestId ile sonuç önbelleği eklenmeli.
- Senkron: nesne durumu ve taşıyıcılar `NetworkVariable`/olay delta'sı; taşınan nesne konumu host'tan 15–20 Hz; bakiye, kargo, seviye, ipucu ve kazı ilerlemesi güvenilir delta + geç katılım snapshot'ı (mevcut `ToSaveData` blokları snapshot olarak kullanılabilir).
- Bağlantı kopması: host `PlayerLeft(playerId)` çağırır (mevcut). Yükseltmeler ekip geneli; kişisel kalanlar çanta, balon slotu ve konum.
- İlk ağ görevi (M3 spike): iki build, localhost; aynı sandık/ipucu/satış için eşzamanlı istek, geç katılım, kopma/yeniden bağlanma. Hedef: 0 çift satış, 0 çift ipucu, 0 kalıcı durum farkı.

**P5 kapanışı (26.11.2026):** kullanıcı P5 manuel testlerini yaptı ve hata bildirmedi (senaryolar tek tek doğrulanmadı); EditMode 225/225, PlayMode 142/142 (Salvage 21/21), Windows build ve izole smoke PASS; gerçek ağ multiplayer NOT_RUN. Commitler 2855874, ba03448, 2b14dc7 push edildi.

## 16 / Bütünleşik döngü ve stabilizasyon (P6)

Tasarım değerleri ve eski/yeni ekonomi tablosu: `docs/GDD_Kurtarma.md`.

| Konu | Karar |
| --- | --- |
| Sonar tuşu | Tek tuş, tek sonar. `SharkCreature.HandlesSonarKey`: sonarlı ve sahibine 30 m yakın köpek balığı tuşu alır; `DiverInstruments.CompanionSonar` aynı kuralı sorar ve el sonarı taramaz. Aksi halde el sonarı tarar. Menü açıkken ikisi de tetiklenmez. |
| Sonar menzili | Kişi listede 12 sn kalır ama yön/mesafe/güç yalnız menzil içindeyken canlıdır; dışında "menzil dışında, son konum haritada" görünür. |
| Kayıtta nesne durumu | `salvagePositions` artık `floating` (0 duruyor/bırakıldı, 1 yükseliyor, 2 yüzeyde) ve `balloonKg` taşır (opsiyonel). Yükseliyor/yüzeyde yük balonuyla geri gelir (`SalvageAuthority.RestoreFloating`, kapasite yeniden doğrulanır). Elde taşınan yük yüklemede bulunduğu yerde bırakılır ve zemine oturur; balonla çekilen yük yüzeyde kalır. Teslim/satılmış nesneler `recoveredSalvage` ile gider. Yenilenen (spawn) ganimet yalnız noktasının durumuyla saklanır. |
| Operasyon hedefleri | `OperationGoals` (Core): 10 sırasız kilometre taşı ("yüz" yalnız hareket girdisiyle sayılır; kayıttan konum yüklemek veya ışınlanma saymaz), `SaveData.goals` (opsiyonel); eski kayıtta mevcut durumdan çıkarılır. HUD yalnız ilk açık hedefi gösterir; "Öğreticiyi atla" gizler. Coral Gardens'ta eski yaratık öğreticisi gösterilmez. |
| Tümünü sat | Tarif malzemesi (hurda) hariç; tek satırdan satılabilir. |
| Harita | Etiketler harita içinde tutulur, harita dışı pinler kenara oturur, çakışan etiketler aşağı kayar. |
| Performans | Dedektör, taşınan yük merkezi, yeniden doğma ve keşif noktası kontrolleri her karede `FindObjectsByType` yerine `SalvageWorld` kayıtlarını kullanır. |

**P6 kapanışı (27.11.2026):** Kullanıcı P6 build'ini oynadı, geri bildirimi olumlu. Sonuçlar: EditMode 228/228, PlayMode 146/146, E2E PASS, build PASS, smoke PASS, multiplayer NOT_RUN. Push: `origin/main` = `5aefea1`.

## 17 / N01 — gerçek multiplayer uygulama planı (uygulanmadı)

Paketler (bu görevde kurulmadı): Unity paket kaydı Unity 6000.3.9f1 için `com.unity.netcode.gameobjects` 2.14.0 ve `com.unity.transport` 2.7.5 sunuyor (26.11.2026, Package Manager araması). N01'in ilk adımı bu sürümleri kurup derlemeyi ve örnek host/client bağlantısını doğrulamaktır.

| Sistem | Bağlantı |
| --- | --- |
| Oyuncu oluşturma ve bağlantı | `NetworkManager` + Unity Transport; Player prefab'ı `NetworkObject` olur ve host tarafından spawn edilir. Oyuncu kimliği `playerId = "player." + OwnerClientId` (bugünkü `SalvageCarrier.PlayerId` yerine). Bağlantı onayında içerik/protokol sürümü kontrol edilir. |
| Oyuncu hareketi | Owner-authoritative `NetworkTransform` (client kendi CharacterController'ını sürer, host mesafe sınırlarını doğrular). Prediction yalnız gecikme kabul edilemezse. |
| Nesne sahipliği | `SalvageWorld` host'ta tek yazıcı. Her `SalvageObject` bir `NetworkObject`; durum (`SalvageStatus`, taşıyıcılar, balon) host'tan `NetworkVariable` ile; konumu host simüle eder ve `NetworkTransform` ile yayar. |
| Kurtarma ve taşıma | `ServerRpc`: Collect, Grab, Release, AttachBalloon; host menzil ve kapasiteyi doğrular (`SalvageAuthority` aynı kalır), sonuç `ClientRpc` geri bildirimi olur. Teslim bölgesi yalnız host'ta çalışır. |
| Ortak ekonomi | `OperationEconomy` host'ta; bakiye/kargo/seviye değişiklikleri güvenilir delta ile tüm client'lara. Sell/SellAll/SellResource/Purchase `ServerRpc` + requestId sonuç önbelleği (bugün istekler zaten hedefini adlandırıyor; tekrar ikinci etki üretmez). |
| Ekipman yükseltmeleri | Ekip geneli seviye host'ta; her client `SalvageCarrier.ApplyUpgrades` ile kendi dalgıcına uygular. Balon slotu ve çanta kişisel kalır. |
| Keşif ve hikâye | `ExpeditionState` host'ta: Locate/Discover/FindClue/Dig `ServerRpc`; ikinci dalgıcın aynı isteği `AlreadyDone`. Sonar sorgusu client'ta yapılabilir, Locate host'ta doğrulanır. Hedefler (`OperationGoals`) ekip geneli. |
| Kayıt ve geç katılım | Yalnız host kaydeder (mevcut `SaveManager`). Geç katılan client'a snapshot: `EconomySaveData`, `ExpeditionSaveData`, `recoveredSalvage`, `salvagePositions` (+ yüzen durum), goals; sonra delta'lar. |
| Bağlantı kopması | Host `SalvageAuthority.PlayerLeft(playerId)` çağırır (bugün `OnDisable` ile test ediliyor): yük düşer, kilit kalmaz. Kişisel çanta/konum client yeniden bağlanınca host kaydından gelir. Host kopması oturumu bitirir (prototipte host migration yok). |

N01 kabul testi: iki build, localhost; aynı sandık, aynı ipucu, aynı satış için eşzamanlı istek; geç katılım; kopma/yeniden bağlanma. Hedef 0 çift satış, 0 çift ipucu, 0 kalıcı durum farkı. Bu testler yapılmadan multiplayer PASS raporlanmaz.

## 18 / V01 — görsel kimlik, 3D modeller ve oynanabilirlik

Stil kararları ve palet: `docs/GorselStil.md`. Blender yok; 51 model `VisualModels.cs` + `ModelKit.cs` ile Unity içinde kodla üretilir (`Atlantis → Build Visual Models`, sahne kurucu da çağırır). Harici asset yok.

| Konu | Karar |
| --- | --- |
| Prefab yapısı | Oyun kökü (collider, bileşen, id/ağırlık/değer değişmedi) + "Model" çocuğu. Collider modelin sınırından hesaplanır, kök önce konumlanır. |
| Ganimet | 10 tür kendi modeliyle (`Loot_*`); ağır yükte balon `Gear_LiftBalloon` prefabı, `floatDepth` model yüksekliğinden. |
| Tekne ve istasyonlar | `Boat_Salvage` (collider yok, görsel), operasyon platformu, teslim beşiği (tetikleyici aynı), satış/mağaza/oksijen/balon rafı; kamp tezgâhı ve bankası. Etiketler `WorldLabel` + derinlik testli `Atlantis/WorldLabelText`. |
| Batıklar ve harabe | Ticaret batığı (loft ahşap gövde, MeshCollider), araştırma gemisi, kırık direk; harabede sütunlar Capsule, parçalar MeshCollider, kürsü collider'sız. |
| Görsel olaylar | Oynanış koduna yalnız olay eklendi: `BuriedSalvage.Dug`, `SalvageObject.Landed`, `SalvageWorld.Delivered`, `DiverInstruments.Scanned`. Görsel tepkiler Presentation'da (`SalvageEffects`, `LiftBalloonVisual`, `BalloonRackVisual`, `DiverViewModel`, `InteractionHighlight`). |
| Taşıma | Tutma noktası 0,85 m aşağı alındı (yük görüşü kapatmasın). |
| Ölçüm | `FrameRateProbe` draw call ve batch'i de yazar (ProfilerRecorder, release build'de çalışır). |

V01 performans (1920×1080, `-atlantisFpsProbe 20 -atlantisFpsAt`, aynı 4 poz, Editor arkada açık, RTX 3060 Laptop). Önce = V01 öncesi build, sonra = V01 build:

| Poz | Ort. FPS önce → sonra | %1 low önce → sonra | Draw call önce → sonra |
| --- | --- | --- | --- |
| Kamp | 450,4 → 376,6 / 469,7 / 456,2 | 51,2 → 15,0 / 75,6 / 78,8 | 133 → 295 |
| Batık | 471,2 → 464,8 | 94,2 → 78,4 | 226 → 411 |
| Gömü | 526,6 → 464,0 | 105,6 → 72,8 | 185 → 307 |
| Tekne | 603,1 → 608,5 | 83,3 → 94,5 | 86 → 168 |

Kampta ilk koşu (build sonrası ilk açılış) bir takılma içerdi; iki tekrar normal. Draw call artışı alt-mesh başına malzeme ve dekordan gelir; tüm pozlar 375+ FPS.

Doğrulama: EditMode 228/228, PlayMode 147/147 (yeni model–collider testi dahil); smoke (izole kayıt kökü, iki açılış, ikinci açılış kaydı sürdürdü, gerçek kayıt değişmedi) PASS; multiplayer NOT_RUN.

Kalan placeholder (Coral Gardens ve Test_Traversal'da ortak eski içerik): köpek balığı ve vatoz gövdeleri, eski ilk tablet (`TabletPickup`), Derinlik Modülü I planı.

**V01 kapanışı (27.11.2026):** Kullanıcı manuel testi 9/9 PASS (sandık taşıma/bırakma, heykel balonla kaldırma, dedektör+kazı, satış ve ekipman alımı, balon rafı, kamp tezgâhı ve banka, ticaret gemisine giriş/çıkış, araştırma gemisi ve kalıntılar, kayıt/yükleme). EditMode 228/228, PlayMode 147/147, build ve smoke PASS, multiplayer NOT_RUN. Push: `origin/main` = `d8a907c`.

| Kullanıcı görsel puanı (V01) | Puan |
| --- | --- |
| Ganimetlerin tanınabilirliği / nesnelerin görselliği | 4 / 4 |
| Kurtarma teknesi / istasyonların okunabilirliği / HUD ve menüler | 5 / 5 / 5 |
| Batık keşfetme heyecanı | 2 |
| Antik kalıntıların gizemi | 1 |
| Ekipman kullanma hissi / kazı ve balon efektleri | 3 / 3 |
| Okyanusun canlılığı / oynamaya devam etme isteği | 3 / 3 |

## 19 / V02 — keşif heyecanı, batıklar ve atmosferik çevre

Stil ve alan tasarımı: `docs/GorselStil.md` §9. Çalışma düzeni: Claude teknik lider ve entegratör; Codex Developer ajanları ayrı dosya sahipliğiyle sırayla (köprü aynı projede tek yazıcıya izin veriyor), bağımsız Codex Reviewer salt okunur.

| Konu | Karar |
| --- | --- |
| Site dosyaları | Her keşif alanının modelleri, ganimet yerleşimi ve süslemesi kendi dosyasında: `Player/Editor/Sites/` (`RuinSite`, `MerchantWreckSite`, `ResearchVesselSite`, `OceanLifeModels`, `CreatureVisuals`). `VisualModels.BuildAll` site tariflerini ekler, `ExpeditionAreaBuilder` yalnız seam'leri çağırır. `ModelKit.AddColor` site renklerini ortak palete çakışmadan ekler. |
| Ganimet konumları | `Loot` tabloları hull-frame `Vector3` (y = 0 deniz tabanı, y > 0 gövde içi yükseklik). Tür, sayı ve sıra id'leri belirler; korunur. Ekonomi, id ve ipucu zinciri değişmedi. |
| Eski kayıtlar | `SalvageObject.RestorePosition`: kayıtlı bırakma noktası artık katı geometri içindeyse (V02'de eklenen iç mekânlar) nesne başlangıç konumuna döner. Arazi, dalgıç ve diğer ganimetler engel sayılmaz. |
| Dekor ve canlılar | Balık sürüsü tek bileşen + `Graphics.RenderMeshInstanced` (balık başına GameObject yok, 45 m mesafe sınırı); yosun salınımı tek `AmbientSway` yöneticisi (35 m); köpek balığı/manta yalnız görsel model + `CreatureSwimMotion`, primitive renderer'lar kapatıldı, AI ve collider aynı. |
| Ekipman | Presentation'da: sonar ekran taraması/ping parlaması, dedektör ibresi ve sinyalle sıklaşan bip, kürek/pompa hamle animasyonu ve tortu akışı, üç kademeli balon şişmesi, taşınan modelin görsel salınımı (`CarrySway`), `AmbientAudio` (su, batık gıcırtısı, kalıntı tonu; 4 kalıcı kaynak). Oynanış kuralları değişmedi. |
| Testler | Yeni PlayMode: kalıntı ve batık rotalarında dalgıç kapsülü hem noktalarda hem ardışık noktalar arasında süpürülür; balonlu yüklerin tüm ayak izi yüzeye kadar açık; eski kayıt bırakma noktası geometri içindeyse eve döner. Araştırma kaydına yaklaşım laboratuvarın açık tarafından (`hull.right`). |
| Ölçüm | `FrameRateProbe` ayrıca yavaş kare (>50 ms) sayısını, GC toplama sayısını ve sahne yüklemesindeki ilk açılış takılmasını (`startupStallMs`, 0,25 sn'den uzun kareler) ayrı yazar. Bu kareler artık ısınma süresine sayılmaz ve ölçüme girmez. `-atlantisProbeDisable TipA,TipB` yalnız tanılama içindir. |

V02 doğrulama: EditMode 228/228, PlayMode 150/150 (3 yeni test dahil), `Builds/ATL-V02` build PASS, izole smoke PASS (iki açılış; ikinci açılış kaydı sürdürdü, dünya saati 28,0 → 56,1 sn, 0 hata, gerçek kayıt değişmedi), multiplayer NOT_RUN. Bağımsız Codex inceleme: kritik bulgu yok. Önemli bulgular (eski kayıt konumu, rota taraması) ve küçük bulgulardan ikisi (yüklemede jeton sesi, teslim ışığında dizi tahsisi) düzeltildi. Ambiyans kliplerinin açılışta üretilmesi ölçüldü (~0,23 sn), bırakıldı.

V02 performansı (1920×1080, aynı oturumda arka arkaya, Editor arka planda açık, RTX 3060 Laptop; minimum donanım değil):

| Poz | Ort. FPS V01 → V02 | %1 low V01 → V02 | Draw call V01 → V02 |
| --- | --- | --- | --- |
| Kamp | 371,1 → 349,3 | 50,7 → 82,7 | 296 → 305 |
| Batık | 335,8 → 369,6 | 33,6 → 133,1 | 411 → 625 |
| Gömü | 369,9 → 351,5 | 51,3 → 146,7 | 307 → 500 |
| Tekne | 421,6 → 397,1 | 60,2 → 127,1 | 168 → 168 |
| Kalıntılar | 370,6 → 318,9 | 51,7 → 93,0 | 223 → 278 |

V01 build'i eski probe ile ölçüldü. Eski probe, ısınma süresine sığmayan yükleme karelerini ölçüme katabiliyordu. Bu yüzden %1 low sütunu yöntem farkı içerir, doğrudan karşılaştırılmamalı. Ortalama FPS ve draw call karşılaştırılabilir.

V02'de sahne yüklenirken ilk karelerde 4,2–4,4 sn takılma ölçüldü. Bunun ~0,23 sn'si prosedürel ambiyans üretimi. Collision mesh ön pişirmesi denendi ve etkisizdi (4,04 → 4,15 sn), geri alındı. Kalanın büyük olasılıkla ilk karede shader ve pipeline oluşturma olduğu düşünülüyor. Oynanış sırasında 50 ms'yi aşan kare yok.

V02 kapanışı (27.11.2026): kullanıcı manuel testi 8/8 PASS; commit'ler push edildi (`origin/main` = `84007d9`). Kullanıcı puanları: ganimet/modeller 4, tekne 4, istasyon/HUD 3, batık 3, kalıntı 3, ekipman/efekt/canlılık 3, devam etme isteği 3. V01'e göre HUD ve istasyonlar 5 → 3, tekne 5 → 4 geriledi; devam isteği 3'te kaldı. Sonraki iş yeni tasarıma geçiştir: `docs/ATL-D00_Gecis_Plani.md`.
