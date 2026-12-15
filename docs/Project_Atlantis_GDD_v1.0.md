# Project Atlantis | Game Design Document
**v2.0 · 12 Aralık 2026 · PC · tek oyuncu · Cozy low poly**

Durum: Tasarım yönü kullanıcı kararıyla değişti (12.12.2026). Dosya adı eski bağlantılar bozulmasın diye `v1.0` olarak kaldı; içerik v2.0'dır. Önceki tasarım (kurtarma, makine, eleme) `docs/archive/GDD_v1.0_kurtarma-makine_2026-12-12.md` dosyasında tarihsel referanstır; çelişkide bu belge geçerlidir. Teknik karşılık: TDD §00 ve §34, yol haritası: `docs/ATL-D00_Gecis_Plani.md` §14.

## 00 | Kesinleşen tasarım kararları (12.12.2026, kullanıcı kararı)
- Oyun **cozy, low poly bir kum kazma, gelişim (incremental) ve otomasyon oyunudur.**
- Bütün kazı ve taşıma araçları **deniz canlılarıdır**. Mekanik cihaz ve metal aparat yoktur.
- Kazılan kum gemiye teslim edildiğinde **doğrudan ortak bakiyeye para** kazandırır. Aynı kumdan iki kez gelir elde edilemez.
- Mineral eleme ve değerli eşya satışı yoktur.
- Oksijen, basınç, ölüm ve eşya kaybetme aktif oynanışta yoktur.
- Yakıt, enerji, açlık, dayanıklılık ve bakım yoktur.
- Gemi mağaza, kum teslim noktası ve operasyon merkezidir.
- Kazıcı Yengeç ve Emici Salyangozun beş gelişim seviyesi, modelleri, animasyonları, binme ve elle kontrol mekanikleri korunur.
- İleride aynı türden birden fazla canlıya sahip olunabilir.
- Kum taşıma görevini **balina** üstlenir.
- Nihai amaç **Atlantis'i kumun altından ortaya çıkarmaktır**. Finalde etkileyici bir şehir görünümü, müzik ve credits vardır.
- Multiplayer şimdilik kapsam dışıdır.

Sayısal değerler sabitlenmez; oynanış testlerinden sonra belirlenir: Atlantis'in fiziksel boyutu, toplam oyun süresi, canlı ve yükseltme fiyatları, kum fiyatı, kesin kazı güçleri ve kapasiteler. Belgedeki sayılar taslaktır.

## 01 | Vizyon
Atlantis halkının torunları olarak küçük bir gemiyle kayıp şehrin üstüne gelirsin. Elinde küçük bir kazıcı yengeç var. Kumu kazar, gemiye taşır, kazandığın parayla canlılarını büyütür ve yeni canlılar alırsın. Canlılar büyüdükçe komut alır, üzerine binilir ve sonunda işi kendileri yapar. Kum azaldıkça Atlantis'in yapıları görünür; son kum tabakası kalktığında şehir bütünüyle ortaya çıkar.

| Tasarım sütunu | Oyuncuya verdiği sebep |
|---|---|
| Rahat kazı | Kumu kazmak ve zeminin gözle görülür değişmesi kendi başına keyifli. |
| Canlı gelişimi | Canlılar fiziksel olarak büyür, güçlenir, yeni iş yapar. |
| Otomasyon | Tekrar eden işi canlılara devretmek; oyuncu daha büyük işe yönelir. |
| Görünür ilerleme | Kazdıkça Atlantis'in yapıları kumdan çıkar. |
| Tamamlanabilirlik | Şehri bütünüyle ortaya çıkarıp finali görmek. |

Ton: sakin, sıcak, meraklı. Korku, survival, savaş ve süre baskısı yoktur.

## 02 | Oyun döngüsü
**Kaz → Gemiye teslim et → Para kazan → Canlı geliştir veya satın al → Otomatikleştir → Atlantis'in yeni bölümünü aç → Tekrar.**

| Motivasyon | Örnek |
|---|---|
| Anlık | Kumun çukurlaşması, kazı sesi, kumun kaybolması. |
| Kısa vadeli | Depoyu doldur, gemiye teslim et, para gör. |
| Orta vadeli | Yengeci büyüt, salyangozu al, komutla çalışan canlıya geç. |
| Uzun vadeli | Kazı ve taşımayı canlılara devret, yeni alanlar aç. |
| Nihai | Atlantis'i tamamen ortaya çıkar; finali izle. |

Başlangıç (ATL-C01): oyuncu gemide 0 parayla ve elinde Sv 1 Kazıcı Yengeçle başlar. Başlangıç görevleri sırasıyla: kum kaz → kumu gemiye teslim et → yengeci geliştir → Emici Salyangozu satın al → salyangozla kum kaz. Kısa, bağlamsal ve atlanabilir; uzun metin yok.

## 03 | Kazı ve kum
- Kazı gerçek ve kalıcıdır: canlının şekli zemine basılır, kazılan kum yok olur ve oyuncunun ya da canlının kum deposuna girer (Arcade hissi, TDD §16–17, §24).
- Depo dolunca kazı durur, kum kaybolmaz.
- Kum gemideki teslim noktasında boşaltılır; teslim edilen her litre ortak bakiyeye para olarak eklenir. Litre fiyatı veriyle ayarlanır (taslak).
- Aynı kum bir kez ödenir: teslim, kumu depodan çıkarır; yeniden yükleme veya tekrar istek ikinci ödeme üretmez.
- Kazı alanları ilerledikçe açılır. Büyük Kazı alanı (64×64 m, 4 m) korunur; Atlantis alanlarının ölçüsü açık karardır.
- Sert katman ve kaya şimdilik kazılamaz engeldir; ileride bir canlı yeteneği olabilir (açık karar).

## 04 | Canlılar
| Canlı | Rol | Durum |
|---|---|---|
| Kazıcı Yengeç | Kıskaçla ritmik, dar ve derin kazı | Oyunda, 5 seviye |
| Emici Salyangoz | Basılı tutunca sürekli, geniş emme | Oyunda, 5 seviye; satın alınır |
| Balina | Kazıcıların deposundaki kumu toplayıp gemiye taşır; kazmaz | C03, 5 seviye; satın alınır |
| Ahtapot | Çok noktalı, eş zamanlı kazı: Sv 1–3 elde 1/2/4 kol, Sv 4 otomatik çok noktalı alan kazısı, Sv 5 sekiz kolla geniş kazı ve binek | C05-A, 5 seviye; satın alınır |
| Istakoz | Ağır kazıcı: yengeçten yavaş, tek hamlede çok daha fazla kum; Sv 3'ten itibaren çift kıskaç, Sv 4 otomatik, Sv 5 dev binek | C05-A, 5 seviye; satın alınır |
| Yeni kazıcı/taşıyıcı türler | Doğal özellikleriyle farklı iş makinesi görevleri | Aday, tür listesi açık karar |

- Seviye yolu: Sv 1–3 elde kullanılır; Sv 4 orta boy, sahaya konup komutla çalışır; Sv 5 dev, üzerine binilir ve elle sürülür. Seviye kazı gücünü, genişliğini, hızını, boyu ve depo kapasitesini büyütür.
- Seviyeler ve yeni canlılar gemideki mağazadan parayla alınır. XP, besleme, açlık, yorgunluk, bakım, çiftleştirme ve koleksiyon yoktur.
- **Canlı filosu (C02, 12.12.2026):** Her canlının kalıcı kimliği, adı, seviyesi, konumu, deposu ve görevi vardır. Aynı türden birden fazla canlı alınabilir. İlk yengeç ve salyangoz "ana canlı"dır: Sv 1–3 elde kullanılır, eski ilerleme onlarda kalır. Gemiden alınan ek canlılar doğrudan Sv 4 (komutla çalışan) olarak gelir; fiyatı veridedir (taslak). Her canlı kendi seviyesinde ayrı geliştirilir.
- Canlı türü ile kazı aleti ayrıdır: tür bir role sahiptir (kazıcı; C03'te taşıyıcı). Balina kazı aleti olmayan taşıyıcı türdür.
- Gemiye bağlı canlı kapasitesi C04 işidir; C02'de sahadaki canlı sayısı sınırlanmaz.
- Eski manta ve köpek balığı prototipleri (bağ kurma mini oyunu, sonar, eyer) aktif oynanışta değildir; kodu arşiv/referanstır.

## 05 | Gemi
Gemi oyunun merkezidir: kum teslim noktası, canlı mağazası ve operasyon merkezi. Eski satış terminali, eleme istasyonları ve ekipman mağazası aktif oynanışta yoktur.

**Gemi gelişimi (C04, 13.12.2026):** Beş gemi seviyesi filo kapasitesini belirler: Sv 1 Küçük Tekne 3, Sv 2 Balıkçı Teknesi 8, Sv 3 Araştırma Gemisi 16, Sv 4 Okyanus Gemisi 32, Sv 5 Atlantis Sefer Gemisi 64 canlı (taslak). Satın alınan bütün kazıcı ve taşıyıcı canlılar ortak kapasiteye sayılır; kapasite doluysa yeni canlı alınamaz ve oyuncuya söylenir. Gemi gemideki mağazadan sıradaki seviyeye yükseltilir; mevcut canlılar, seviyeleri, depoları, görevleri ve kazı alanları korunur. Eski kayıtta kapasiteyi aşan filo silinmez, yalnız yeni alım durur. Her seviye gövde ve güverte olarak değişir (yalnız ölçek değil), low poly ve cozy; kazı makinesi veya mekanik kazı ekipmanı yoktur. Yakıt, bakım, hasar ve gemi sürüşü yoktur. Fiyat ve kapasite veridedir.

## 06 | Otomasyon
Otomasyon makine, boru veya pompa değil, canlı davranışıdır:
- Oyuncu kazı alanını zemin üzerinde dikdörtgen olarak işaretler ve bir veya birden çok canlıyı (Sv 4+) alana görevlendirir. Canlılar alandaki kazılmamış noktaları kendileri seçer; aynı noktayı iki canlı almaz, canlılar birbirini engellemez.
- Deposu dolan canlı kuma gömülür, kumun içinden geminin altındaki **teslim kabuğuna** gider, kumu teslim eder (para doğrudan bakiyeye, aynı kural) ve yine kumun içinden alana döner. Yürüyen canlılar su yüzeyine çıkmaz; derin çukurdan çıkış da kumun içinden olur (C02 kararı, taslak).
- Alan tamamen kazılınca canlılar alanda bekler ve oyuncuya bildirim gider. Oyuncu görevi istediği an iptal edebilir veya canlıyı geri çağırabilir; toplu görevlendirme ve toplu geri çağırma vardır.
- **Balina taşıması (C03, 13.12.2026):** Balina kazmayan taşıyıcıdır, suda üç boyutlu yüzer. Dolmaya yaklaşan kazıcıya gider, kumunu kendi deposuna alır (kazıcı kazmayı sürdürür), yeri varsa başka kazıcılardan da toplar, dolunca veya hedef kalmayınca gemiye teslim eder ve işe döner. Kumun kazıcıdan balinaya geçmesi para üretmez; para yalnız gemiye teslimde kazanılır. Aynı kazıcıya birden çok balina yönelmez. Balina yoksa C02 teslimi aynen çalışır; balina zorunluluk değil, verimlilik avantajıdır.
- Balina seviyeleri: Sv 1 Yavru Balina (elle komut: takip, bekle, geri çağır, kum topla, teslim et), Sv 2 Genç Balina (daha çok kapasite ve hız), Sv 3 Yetişkin Balina (bir turda birden çok kazıcıdan toplama), Sv 4 Büyük Balina (tam otomatik taşıma), Sv 5 Dev Balina (yüksek kapasite, üzerine binilir, üç boyutlu yüzme kontrolü, elle toplama ve teslim). Her seviye boy, gövde, renk ve ayrıntıda değişir; mekanik parça veya konteyner yoktur. Fiyat, kapasite ve hız veridedir (taslak).
- Canlı yönetim ekranı (G): her canlı için tür ve ad, seviye, görev, kum doluluğu, durum ve Görev ver / Geri çağır / Geliştir.
- Kapalı oyunda üretim yoktur. Otomasyon angaryayı azaltır; oyuncunun hedefi yeni alanları açmak ve Atlantis'i ortaya çıkarmaktır.

## 07 | Dünya ve Atlantis
- Atlantis kumun altındadır. Kazı ilerledikçe yapılar kademeli görünür (kazıyla açığa çıkan nesne altyapısı korunur).
- Alanlar ilerledikçe açılır; açığa çıkma ilerlemesi oyuncuya gösterilir (yüzde veya aşama, C05).
- Bütün okyanusun kazılması zorunlu değildir; zorunlu olan Atlantis'in belirlenen alanlarıdır.
- Ölçü, bölge sayısı ve derinlikler oynanış testinden sonra belirlenir.

## 08 | Oyuncu ve dalış
- Birinci şahıs yüzme ve mevcut kamera korunur; binekte üçüncü şahıs.
- Oksijen, basınç, sağlık, ölüm ve eşya kaybı aktif oynanışta kapalıdır. Başı saran baloncuk yalnız görseldir.
- Eski dalgıç ekipmanları (dedektör, sonar, tarayıcı, mıknatıs, kesici, vinç, kaldırma balonu, su jeti, matkap) mağazada, HUD'da ve ekipman seçiminde görünmez.

## 09 | Görsel dil, müzik ve final
- Çevre cozy low poly: sıcak sığ sular, okunaklı siluetler, sade malzeme paleti. Canlılar mevcut stilize modelleriyle korunur (Art Bible §5).
- Dinamik müzik korunur (yüzey, su altı, antik kalıntılar; TDD §33). Final için ayrı müzik planlanır.
- Final: Atlantis'in son zorunlu bölümü açığa çıkınca şehir görünümü sinematiği, final müziği ve credits oynar. Final tek sefer tetiklenir; sonrasında serbest oyun önerilir.

## 10 | Karakterler ve hikâye
Oyuncular kayıp memleketleri Atlantis'i arayan Atlantis halkının torunlarıdır; canlılarla birlikte çalışmak bu kültürün parçasıdır. İki temel karakter (bir erkek, bir kadın Atlantisli): küçük ve sevimli oranlar, büyük yana uzanan kulaklar, kültürel örgülü saçlar, hafif biyolüminesans cilt desenleri, geleneksel kıyafetler, kadim-pastel palet. Görsel kurallar `docs/Project_Atlantis_Art_Bible.md`. Hikâye minimumdur: çevresel işaretler ve ortaya çıkan mimari anlatır.

## 11 | Kapsam dışı
Mekanik cihaz, metal aparat, araç ve robot; boru, pompa, elektrik; yakıt, enerji, açlık, dayanıklılık, bakım; mineral eleme ve değerli eşya satışı; hazine, batık ve eşya kurtarma; ipucu ve keşif noktası zinciri; crafting; oksijen, basınç, ölüm ve eşya kaybı; savaş ve tehlikeli canlılar; multiplayer (şimdilik); süreli görevler ve sonsuz final sonrası grind.

Eski sistemlerin kodu şimdilik silinmez; aktif oynanışta kapalıdır ve kayıt uyumluluğu için okunur (TDD §34).

## 12 | Açık kararlar
Atlantis'in boyutu ve bölgeleri; toplam oyun süresi; kum litre fiyatı, canlı ve gemi fiyatları; kesin kazı güçleri ve kapasiteler; sert katmanın rolü; gemi canlı kapasitesi; yeni canlı türleri; balinanın kontrol biçimi; final sinematiği ve credits içeriği.

## 13 | Tarihçe
Geçerli kalan kabul edilmiş kararlar: D05 Büyük Kazı alanı (depo dolunca kazı durur, kum kaybolmaz); D06.0–D06.3.1 yengeç ve salyangoz, beş seviye, komut, binme, binek hareketi (TDD §25–32); ATL-A01 dinamik müzik (TDD §33); ART05 karakter seçimi.

Geçersiz (arşiv): D01.3 dört alet ailesi ve D03 ekipman genişletmesi (su jeti, matkap, dedektör, sonar, mıknatıs, kesici, vinç), D02.1 eleme ve mineral ekonomisi, D04 büyük kurtarma ve balonlar, P5 ipucu ve keşif noktaları, crafting ve kamp bankası, oksijen/basınç/ölüm cezası, D07 manta/köpek balığı planı, D08 boru tabanlı otomasyon, D11 co-op. Ayrıntı: arşiv GDD ve D00 §14.
