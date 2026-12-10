# Project Atlantis | Art Bible

**v1.0 · 03.12.2026 · ATL-D06.0.1** · Durum: kullanıcı kararlarına dayanır. Çelişkide bu belge ve GDD §00 / §00.1 esastır; `GorselStil.md` çevre varlıkları için geçerli kalır.

Ana referans: `docs/references/Atlantean_Character_Concept_v1.png` (onaylı renkli karakter konsepti, kullanıcı tarafından verildi). Karakterlerde yeni sanat yönü icat edilmez; siluet, yüzler, oranlar ve kıyafetler bu konsepte sadık kalır.

## 1. Hikâye çerçevesi

Oyuncular, batık memleketleri **Atlantis**'i arayan Atlantis halkının torunlarıdır. Kayıp uygarlığın bilgisi aileden aileye taşınmış küçük topluluklarda yaşarlar. Kazı canlıları (Kazıcı Yengeç, Emici Salyangoz ve sonrakiler) bu kültürün bir parçasıdır: Atlantisliler denizle ortaklık kurar, alet yerine canlılarla çalışır. Final hedef Atlantis'i kumdan ortaya çıkarmaktır (GDD §00).

## 2. Genel stil

- **Stylized 3D / Mid Poly**; yuvarlak, organik, pürüzsüz hatlar. Aşırı gerçekçi, plastik görünümlü veya ilkel şekil birleşimi nihai teslim değildir.
- Sevimli ama oyuncak gibi olmayan; sıcak, kadim, hafif gizemli.
- Konseptteki çizimin yumuşak gölgelendirmesi, sınırlı kontrast ve pastel doygunluk modele taşınır.

## 3. Atlantisli karakterler

| Özellik | Kural |
|---|---|
| Oran | Küçük ve sevimli; büyük baş (yaklaşık 1/3–1/3,5 boy), kısa bacaklar, yuvarlak eller, büyük ifadeli gözler. |
| Kulaklar | Büyük, yana ve hafif yukarı uzanan, sivri uçlu, özgün; iç yüzde turkuaz parlayan kıvrım desenleri. |
| Saç | Kültürel örgüler: erkekte kalın örgüler/dreadlock'lar, bantlar ve boncuklar; kadında topuz + örgüler + dalgalı tutamlar, deniz kabuğu ve inci süsler. |
| Cilt | Sıcak tonlar; yanakta, alında ve kulakta **hafif biyolüminesans** turkuaz kıvrım desenleri (yumuşak ışıma, abartısız). |
| Solunum | Akciğerli; **solungaç ve balık pulu yok**. |
| Kıyafet | Geleneksel Atlantis: çapraz bağlı kısa kollu üst, geniş kuşak/kemer, Yunan anahtarı (meander) ve dalga desenli kenarlar, erkekte bol şalvar, kadında katlı etek; bileklikler, deri sandalet ve bandajlı ayak bilekleri; kabuk ve püskül süsler. |
| Aksesuar | Kabuk küpeler, boncuk-kabuk kolye, desenli bileklik, kabuklu kemer/çanta, mercan tacı, saç süsleri. Hepsi modüler bağlantı noktalarına takılır. |
| Yüz ifadeleri | Konseptteki dört ifade temel alınır: sevinç, şaşkınlık, kızgın/üfleme, yıldızlı heyecan (blendshape). |

**Renk paleti (kadim ve pastel):** turkuaz/deniz yeşili `#5FA8A0`, kum altını `#D9AE5F`, krem `#EADFC8`, gül kurusu `#C9867A`, lavanta `#8A86C2`; desen motifleri dalga, meander ve nilüfer. Parlayan desenler turkuaz-beyaz.

### Nerisi · Birinci ve üçüncü şahıs yüzme

ART05’te Keşifçi ve Mercan Bekçisi aynı kapsül ve göz kamerası düzenini kullanır. Baş, saç, başlık ve oksijen zarı yerel kamerada `AtlanteanHead` maskesiyle gizlenir. `Swim` ve `FastSwim` kliplerindeki yüzme yükselmesi ile gövde eğimi, yalnız birinci şahıs pozunda bağ pozuna yaklaştırılır. Aşağı bakışta tunik nişan alanından çekilir ve botlar görünür. Eldeki yengeç ve salyangoz iki avuçtan desteklenir. Yukarı bakarken eller ve canlı göz hizasının altında kalır.

Üçüncü şahısta tüm model, baloncuk ve onaylı klip gövde hareketi görünür. Karakter seçiminde aynı onaylı varlıklar kullanılır. [Unity uygulama ve görsel doğrulama notları](ATL-ART05_Sinematik_Karakter_Secimi.md#birinci-şahıs-yüzme)

## 4. Oksijen baloncuğu

Başı çevreleyen şeffaf, hafif sedefli/iridesan hava küresi. Yüz, saç ve kulaklar görünür kalır; kenarlarda ince parıltı. Su altında görünür, yüzeyde kaybolur. Birinci şahıs kamerayı engellemez. Mekanik değildir: oksijen ve basınç kuralları değişmez.

## 5. Kazı canlıları

GDD §00.1 ve TDD §25. Aynı sanat ailesi: yuvarlak gövdeler, büyük parlak gözler, göz kapakları, pastel-doygun renkler, 1 malzeme + 2K doku. Elde tutuşta (Sv 1–3) canlı ekranın sağ alt tarafında durur; iki el canlının alt yanlarını avuçlar yukarı ve içe dönük destekler, eller ve bilekler birbirine ve canlıya girmez; canlının çalışan organı (kıskaç, emiş ağzı) gerçek kazı noktasına yönelir (ATL-D06.2.1).

**Büyüme seviyeleri (ATL-D06.1, TDD §27).** Seviye 1, kullanıcının 5/5 verdiği modeldir ve değişmez. Büyüme yalnız ölçekle gösterilmez; her seviye okunur bir anatomik fark ekler, yüz, gözler, palet ve sevimlilik aynı kalır, sert/saldırgan dikenler kullanılmaz. Toplam boy yaklaşık ×1 / ×1,15 / ×1,3.

| Canlı | Seviye 2 | Seviye 3 |
|---|---|---|
| Kazıcı Yengeç | "Güçlü Yengeç": büyük kıskaç ×1,25 (kalın avuç, geniş kesici kenar, iri yuvarlak dişler), kabukta kenar sırtı ve iki yuvarlak çıkıntı, daha kalın bacaklar | "Dev Kazıcı": kepçe gibi derin büyük kıskaç ×1,5, üç üst üste zırh bandı, alçak sırt tepesi, dört yuvarlak çıkıntı |
| Emici Salyangoz | "Geniş Ağızlı": ağız ×1,25, kalın dudak kenarı ve bir fırfır sırası, kabukta +½ tur ve büyüme çizgileri | "Büyük Emici": trompet biçimli ağız ×1,5, ikinci fırfır sırası, +1 tur, yüksek sivri kabuk ve sarmal sırt boyunca yuvarlak kabartılar |

**Orta boy (Sv 4, ATL-D06.2).** Sahada çalışan dünya modeli, toplam boy ≈ ×1,9. Yengeç: kepçe gibi geniş kazı kıskacı ve güçlendirilmiş menteşe, sağlam kazma kıskacı, tam zırhlı kenar ve sırt tepesi, kum için geniş ayak tabanları. Salyangoz: çift fırfırlı geniş emiş ağzı ve görünür iç halka, +1,5 kabuk turu ve kabartılı sarmal sırt, dalgalı etekli geniş ayak. Yüz, gözler, palet ve sevimlilik aynı. Yeni yerinde klipler `Walk` (yengeç 1–31, salyangoz 1–49) ve `Swim` (yengeç 1–37, salyangoz 1–43); dönüş `Walk` kullanır. Orta boy canlı elde tutulmaz; yalnız sahada çalışır (ATL-D06.2.1).

**Binilebilir dev (Sv 5, ATL-D06.3).** Yengeç 3,9 × 3,8 m: L4'ten çok daha derin ve geniş kepçe kıskaç, güçlendirilmiş ikinci kıskaç, pedli kalın bacaklar, çok katlı zırh ve sırtta binici çanağı (`Seat`). Salyangoz 3,6 m: üç fırfır sıralı çok geniş emiş ağzı ve iç halka, +2 tur kabuk ve kabartılı sarmal sırt, güçlü geniş gövde; kabuğun önünde oturma yeri. Yüz, gözler, palet ve sevimlilik aynı. Klipler Idle, Walk, Swim, iş klipleri (yengeç temas karesi 12/9, salyangoz ağız açılışı 14). Binici `Seat` soketinde oturur, kamera arkadan takip eder.

Satın almada kısa (~0,7 sn) büyüme geçişi, canlının renklerinde parıltı halkası ve yumuşak bir çan sesi oynar. Mağaza ikonları her seviyede aynı kamera ve ışıkla pişirilir ki boy farkı görünsün.

**Karakterler (03.12–05.12.2026).** Üç 3D karakter denemesi reddedildi ve `Art/Characters/Archive` altında saklanıyor. Son karakter modellemesi oyunun son geliştirme aşamasına ertelendi; §3 kuralları ve onaylı konsept geçerlidir. Oyundaki gövde geçici yer tutucudur, görsel kabul almış sayılmaz.

## 6. Teknik bütçe

| Varlık | Üçgen | Doku | Not |
|---|---|---|---|
| Küçük canlı | 5.000–15.000 (büyüme seviyesi 3'te ≤ 22.000) | 1–2K | Tek malzeme tercih. D06.1 ölçümü: yengeç 14.704 / 17.368 / 20.032, salyangoz 14.976 / 18.612 / 21.436. Orta boy (Sv 4) sahada ≤ 30.000: yengeç 26.488, salyangoz 27.948. Binilebilir dev (Sv 5) ≤ 40.000: yengeç 29.448, salyangoz 36.280. |
| Oyuncu karakteri | 15.000–40.000 (aksesuarsız taban) | 2K | Ortak iskelet, yüz blendshape'leri, LOD önerilir. |
| Büyük canlı (gelecek) | 15.000–40.000 | 2K | LOD. |

Bunlar başlangıç değerleridir; görsel kalite ve ölçülen performansa göre ayarlanır.

## 7. Üretim

Blender 5.3 (Steam) ile deterministik Python betikleri; kaynaklar `Art/<Grup>/Source`, inceleme render'ları `Art/<Grup>/Renders`, Unity çıktıları `Assets/Atlantis/Content/<Grup>/`. `.blend` dosyaları göreli yol kullanır. Ortak karakter iskeleti ileride yüz ifadeleri, el sallama, dans, işaret etme ve ortak taşıma animasyonlarını taşıyacak şekilde adlandırılır (Unity Humanoid uyumlu kemik adları).
