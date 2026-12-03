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

## 4. Oksijen baloncuğu

Başı çevreleyen şeffaf, hafif sedefli/iridesan hava küresi. Yüz, saç ve kulaklar görünür kalır; kenarlarda ince parıltı. Su altında görünür, yüzeyde kaybolur. Birinci şahıs kamerayı engellemez. Mekanik değildir: oksijen ve basınç kuralları değişmez.

## 5. Kazı canlıları

GDD §00.1 ve TDD §25. Aynı sanat ailesi: yuvarlak gövdeler, büyük parlak gözler, göz kapakları, pastel-doygun renkler, 1 malzeme + 2K doku. Elde tutuşta oyuncunun elleri canlıyı destekler; canlının çalışan organı (kıskaç, emiş ağzı) gerçek kazı noktasına yönelir.

## 6. Teknik bütçe

| Varlık | Üçgen | Doku | Not |
|---|---|---|---|
| Küçük canlı | 5.000–15.000 | 1–2K | Tek malzeme tercih. |
| Oyuncu karakteri | 15.000–40.000 (aksesuarsız taban) | 2K | Ortak iskelet, yüz blendshape'leri, LOD önerilir. |
| Büyük canlı (gelecek) | 15.000–40.000 | 2K | LOD. |

Bunlar başlangıç değerleridir; görsel kalite ve ölçülen performansa göre ayarlanır.

## 7. Üretim

Blender 5.3 (Steam) ile deterministik Python betikleri; kaynaklar `Art/<Grup>/Source`, inceleme render'ları `Art/<Grup>/Renders`, Unity çıktıları `Assets/Atlantis/Content/<Grup>/`. `.blend` dosyaları göreli yol kullanır. Ortak karakter iskeleti ileride yüz ifadeleri, el sallama, dans, işaret etme ve ortak taşıma animasyonlarını taşıyacak şekilde adlandırılır (Unity Humanoid uyumlu kemik adları).
