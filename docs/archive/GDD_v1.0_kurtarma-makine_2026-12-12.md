# Project Atlantis | Game Design Document
**v1.0 · 27 Kasım 2026 · PC · 1–4 oyuncu · Low Poly**

Durum: Tasarım yönü onaylandı; sayısal denge ve içerik ayrıntıları prototipte doğrulanacak. Bu belge yeni tasarım için ana GDD'dir. Eski kurtarma tasarımıyla çelişen konularda bu belge esas alınmalıdır. Kaynak kod henüz bu tasarıma geçirilmedi.

## 00 | Tasarım yönü güncellemesi (ATL-D05, 02.12.2026, kullanıcı kararı)
Project Atlantis artık öncelikli olarak **su altı kum kazma ve makine geliştirme** oyunudur. Aşağıdaki maddeler kesinleşmiştir ve bu belgenin eski maddeleriyle çelişirse esas alınır:

- Ana mekanik kum kazmadır; ana motivasyon devasa kazılar ve güçlü makinelerdir.
- Kazılan kum kalıcı olarak yok olur. Kumun kendisi değersizdir; içindeki malzemeler değerlidir.
- Eleme (tortudan malzeme) ve doğrudan keşif (kazıda açığa çıkan nesne) birlikte bulunur.
- Kazı alanları ilerledikçe açılır.
- Makine ve gemi satın alma/yükseltme; manuel kazıdan otomasyona geçiş; depo, hortum ve otomatik taşıma; basit elemeden modüler işleme sistemine geçiş.
- Oksijen ve basınç hafiftir (ceza değil, sınır).
- Final: Atlantis'i ortaya çıkarmak.
- Yok: üs inşası, koleksiyon, crafting, dayanıklılık.

**Çelişen eski maddeler (silinmedi, bu bölüm esas):**
- §01 tür tanımı "keşif odaklı incremental kazı ve kurtarma simülasyonu" → kurtarma ikincil; ana eksen kazı + makine.
- §01 "Her büyük yatırım yeni bir eylem ... açmalıdır" korunur, ancak büyük yatırımlar öncelikle kazı makineleri, taşıma ve işleme hattıdır.
- §03 hassas temizlik (fırça, basınçlı su) ve §05 ek el aletleri → ana döngüde değil; D03.1'den beri yalnız eğitim alanında.
- §07 oksijen/sağlık/basınç "korunur" → hafif tutulur; derinlik ilerlemesi makine/ekipmanla açılır.
- §02 ve §04 kurtarma operasyonları (D04) korunur; kazının içinde doğrudan keşif olarak yer alır.
- Mevcut isteğe bağlı crafting ve banka kodu kayıt uyumluluğu için korunur; yeni içerikte kullanılmaz.

**ATL-D05 (kullanıcı kabulü 03.12.2026, 5 kriter 4/5):** Coral Gardens'ta 64×64 m, 4 m derin geniş kazı alanı. Kazılan kum yok olur; depo dolunca kazı durur ve kum kaybolmaz (kullanıcı kararı 10.12.2026, ATL-D06.3.1; önceki kural: fazla kum atılırdı). Farklı derinliklerde buluntular, en derinde iki balonla kaldırılan hazine. Ölçek ve performans TDD §24.

## 00.1 | v2.1 Biyolojik kazı (ATL-D06.0, 03.12.2026, kullanıcı kararı)
Kazı ekipmanları **fantastik deniz canlılarıdır**. Bu bölüm §00 ile birlikte esastır; §05'teki makine/araç listesiyle çelişirse bu bölüm geçerlidir.

- Canlılar parayla satın alınır. Her türün kendi uzmanlığı ve büyüme yolu vardır; geliştikçe fiziksel olarak büyür ve güçlenir.
- Küçük canlılar elde kullanılır; orta boy canlılara komut verilir; büyük canlıların üzerine binilir; ileri oyunda otomatik çalışırlar.
- Aktif canlı kapasitesi gemiye bağlıdır.
- Yok: açlık, yorgunluk, bakım, çiftleştirme, koleksiyon.
- Kazı ana mekaniktir; final Atlantis'in ortaya çıkarılmasıdır.
- İlk iki küçük canlı (D06.0): **Kazıcı Yengeç** kürek mekaniğini, **Emici Salyangoz** vakum mekaniğini kullanır. Kazı davranışı, kimlikler ve kayıt hakları değişmez; yalnız görünüm, animasyon, ses ve isimler canlıdır. Büyüme, komut, binme ve otomasyon sonraki görevlerdedir.

**ATL-D06.0 (taslak, kullanıcı kabulü bekliyor):** Kazıcı Yengeç ve Emici Salyangoz oyunda; Blender kaynakları `Art/Creatures`, ayrıntı TDD §25.

**ATL-D06.1 Canlı gelişimi (05.12.2026, kullanıcı kabulü bekliyor):** İki küçük canlının her biri kendi üç seviyeli yolunda büyür. Seviye kazı gücünü, kazı genişliğini, kazı hızını ve fiziksel boyutu artırır; seviyeler yalnız teknedeki Ekipman Mağazası'ndan **parayla** alınır. Açlık, XP, besleme, bekleme süresi ve bakım yoktur. Fiyatlar (build'de ölçülen gelire göre; oynanış testine göre ince ayar): Kazıcı Yengeç başlangıçta sahip olunur, Sv2 2000, Sv3 3000 (önceki seviyenin ≈ 2 dk aktif geliri); Emici Salyangoz 500 ile alınır, Sv2 1500, Sv3 2500 (salyangoz döngüsü tekne işlemesiyle sınırlı, seviyeler geliri yalnız %2,7 / %1,4 artırır; alan ve konfor yükseltmesi olarak fiyatlandı). Ayrıntı TDD §27, görünüm Art Bible §5.

**ATL-D06.2 Komutla çalışan canlılar (08.12.2026, kullanıcı kabul etti):** Her iki canlıya dördüncü, orta boy gelişim aşaması (Orta Kazıcı 5000, Orta Emici 4000; taslak) eklendi. Elde Sv 3 gibi kullanılır; yere bırakılınca orta boy gövdesiyle komutla çalışır: **G** menüsünden Takip et, Burayı kaz (oyuncunun nişanı), Bekle, Geri çağır, Eline al. Durumlar: Elde, Takip ediyor, Hedefe gidiyor, Kazıyor, Bekliyor, Geri dönüyor. Sahada çalışan canlının kendi sınırlı tortu deposu vardır (yengeç 300 L, salyangoz 600 L); dolunca durup bildirir, tortu **E** ile oyuncuya elle aktarılır. Aynı anda en çok 2 canlı sahada (geçici; D07'de gemi kapasitesine bağlanacak). Otomatik taşıma, hortum ve üretim hatları sonraki görevlerde. Ayrıntı TDD §29.

**ATL-D06.2.1 Canlı tutuşu düzeltmesi (08.12.2026, kullanıcı kabul etti):** Sv 1–3 canlılar elde ekranın sağ alt tarafında, iki elle alttan ve yanlardan desteklenerek tutulur; nişan noktası hiçbir bakış açısında (0°–85°) canlı, kollar veya oyuncunun gövdesiyle kapanmaz. Kazıda kıskaç ve emiş ağzı gerçek kazı noktasına döner. **Sv 4 orta boy canlılar elde kullanılmaz:** satın alınınca elden çıkar, yalnız **G** ile sahaya konup komutla çalışır; "Eline al" komutu "Topla" oldu, toplanan canlının durumu "Yanında". Ayrıntı TDD §30.

**ATL-D06.3 Binilebilir canlılar (08.12.2026, kullanıcı kabul etti):** Her iki canlıya beşinci, binilebilir dev aşama (Dev Binek Kazıcı 12.000, Dev Binek Emici 10.000; taslak) eklendi; boy yaklaşık 3,6–3,9 m. Sahadaki Sv 5 canlıya yaklaşıp **E** ile binilir ve inilir; binerken kamera üçüncü şahsa geçer, inince birinci şahsa döner. Oyuncu canlıyı **WASD** ile doğrudan sürer, **Space** ile önündeki en çok 1,5 m yüksek kenara sıçrar; iniş yeri ve yol önceden denetlenir, uygun kenar yoksa canlı yerinde kalır. Yengeç **sol tıkla** güçlü kıskaç vuruşuyla geniş ve derin kazar; salyangoz **basılı tutunca** sürekli emer ve hareket ederken geniş şeritler açar. Kapasite yengeç 1.500 L, salyangoz 3.000 L; tortu G menüsündeki **Tortuyu al** ile elle oyuncuya aktarılır (Sv 4'te E aktarımı sürer). Sv 4 komut sistemi Sv 5'te de çalışır; binilen canlıya verilen komut önce indirir. Binek kazısı yalnız binek üzerindeyken yapılan yeni basışla başlar (binmeden önce basılı tutulan tuş kazmaz). Açlık, enerji, bakım, hortum ve otomasyon yok. Ayrıntı TDD §31.

**ATL-D06.3.1 Binek hareketi ve tortu dengesi (10.12.2026):** Sv 5 bineklerde W/S canlıyı kendi yönünde ileri ve geri hareket ettirir, A/D gövdeyi döndürür. Sv 4 yengeç ve salyangoz depoları sırasıyla 6.000 ve 7.200 L, Sv 5 depoları 16.000 ve 21.000 L oldu. Büyük Kazı alanında depo yeni bir kesiyi karşılayamadığında kazı durur. Ayrıntı TDD §32.

**Çelişen eski maddeler (silinmedi):** §05 ekipman/araç listesi (scooter, mini denizaltı, iş makineleri) ve §00'daki "makine" ifadesi → büyük işleri canlılar yapar; gemi canlı kapasitesini taşır. GorselStil.md'deki "düşük poligon, düz renkli, Blender yok" kuralı canlılar için geçersizdir (aşağıdaki sanat yönü).

**Sanat yönü (03.12.2026, kullanıcı kararı):** Stylized 3D / mid poly. Yuvarlak, organik, pürüzsüz hatlar; sevimli ama oyuncak gibi olmayan özgün anatomi; kaliteli renk geçişleri ve malzemeler; belirgin gözler ve yüz ifadeleri; türe özgü doğal animasyon. Blender ile üretim, uygun topoloji, smooth shading, UV, rig, gerektiğinde normal map. Bütçe (kesin sınır değil): küçük canlılar 5.000–15.000 üçgen, büyükler 15.000–40.000, doku 1K–2K, büyüklerde LOD. Hedef ticari oyun kalitesi; prototip ilkel şekil birleşimleri nihai teslim değildir. Mevcut çevre varlıkları bu görevde yeniden modellenmez.

## 00.2 | Atlantisli karakterler ve hikâye (ATL-D06.0.1, 03.12.2026, kullanıcı kararı)
Oyuncular kayıp memleketleri Atlantis'i arayan Atlantis halkının torunlarıdır; biyolojik ekipmanlar bu uygarlığın kültürünün parçasıdır. İki temel karakter (bir erkek, bir kadın Atlantisli): küçük ve sevimli oranlar, büyük yana uzanan kulaklar, kültürel örgülü saçlar, hafif biyolüminesans cilt desenleri, geleneksel kıyafetler, kadim-pastel palet, akciğerli (solungaç ve pul yok). Başı saran şeffaf oksijen baloncuğu görseldir; oksijen/basınç mekaniği değişmez. Aksesuar ve renk özelleştirmesi için modüler bağlantı noktaları hazırlanır; tam özelleştirme ekranı ve co-op görünürlüğü sonraki işlerdir. Görsel kurallar: `docs/Project_Atlantis_Art_Bible.md`, onaylı konsept `docs/references/Atlantean_Character_Concept_v1.png`.

**ATL-D06.0.1 (taslak, kullanıcı kabulü bekliyor):** iki karakter oyunda; oyuncu tam gövdeyle oynar, canlılar ellerle tutulur, baloncuk yalnız su altında; ayrıntı TDD §26.

## 01 | Vizyon ve tasarım ilkeleri
Küçük bir dalış teknesi ve basit bir kürekle başla. Deniz tabanını kaz, tortudan değerli malzemeleri ayır, gömülü hazineleri ve batıkları kurtar. Gelirinle yeni aletler, araçlar ve gemiler satın al; tekrar eden işleri otomatikleştir. Sonunda Atlantis'in büyük kazı operasyonlarını tamamlayıp merkezindeki sarayı ortaya çıkar.

Tür: keşif odaklı incremental kazı ve kurtarma simülasyonu. Tek başına veya dört kişiye kadar co-op. Birinci şahıs dalış, araçlarda makineye uygun kontrol. Atmosfer sığ bölgelerde rahatlatıcı, derinlerde gizemli ve zaman zaman ürkütücü; korku veya survival oyunu değil.

| Tasarım sütunu | Oyuncuya verdiği sebep |
|---|---|
| Kazı ve keşif | Kumun altındaki bilinmeyeni merak etmek; dünyada kalıcı değişim görmek. |
| Çeşitlilik | Yeni ekipmanla yeni bir iş yapabilmek; aynı hareketi sürekli tekrarlamamak. |
| Ekonomik büyüme | Daha büyük kurtarma işleri, makineler ve gemiler için yatırım yapmak. |
| Özgürlük | Aynı anda farklı hedefler arasından seçim yapmak. |
| Tamamlanabilirlik | Büyük keşifleri tamamlayıp Atlantis sarayını açığa çıkarmak. |

Moon Sweepers'tan alınan ders: tekrarlanan hareket, sınırlı ekipman ve keşif eksikliği oyuncuyu sıkıyor. Sadece daha hızlı kazma veya daha büyük sayılar üretme yeterli değildir. Her büyük yatırım yeni bir eylem, erişim veya operasyon açmalıdır.

Kapsam dışı: koleksiyon, müze, eser kataloğu ve set tamamlama; zorunlu üs inşası, crafting tarif zincirleri, açlık/susuzluk, ekipman dayanıklılığı, eser hasarı, savaş, zorunlu süreli görevler ve sonsuz final sonrası grind. Süre hedefi veya takvim kısıtı konulmaz.

## 02 | Oyun döngüsü ve motivasyon
**Keşfet → Kaz → Kurtar → İşle ve sat → Satın al → Yeni olanaklara eriş → Tekrar keşfet.**

Her dalışın tamamı aynı döngüyü izlemek zorunda değil. Oyuncu tortu kazarken bir sandığın köşesini görebilir, küçük kazıyı bırakıp sandığı kurtarabilir veya daha ağır bir nesneyi haritada işaretleyip uygun araçla dönebilir. Büyük keşifler el yapımı ve sabit; küçük ganimetler rastgele dağıtılır. Ana hedefler rastgele şansa bağlı değildir.

| Motivasyon | Örnek |
|---|---|
| Anlık | Dedektör sinyaline bak; kumdan çıkan nesneyi tanı. |
| Kısa vadeli | Tortuyu ele, satış yap ve vakum satın al. |
| Orta vadeli | Gömülü batığı aç, vinçli gemiye yatırım yap. |
| Uzun vadeli | Yeni derinliklere eriş, otomasyon kur, Atlantis'e ulaş. |
| Nihai | Zorunlu büyük operasyonları tamamla, merkez sarayını ortaya çıkar. |

Önerilen başlangıç: küçük tekne, basit tüp, kürek, küçük envanter, manuel elek ve fener; görünür yarı gömülü ilk sandık. Kısa bağlamsal öğretici, atlanabilir; uzun metin yok. İlk satıştan sonra anlamlı ekipman alımı mümkün olmalı. Oyuncunun ilerlemesi için ilk gelir yolu garantili olmalı; nadir ganimet zorunlu olmamalı.

Oturum örneği: tortu kaz → elekten gümüş ve sikke çıkar → vakum al → gömülü bir batığı keşfet → kaldırma kapasitesi yetersiz ağır yükü işaretle → alternatif mineral veya hazine avından gelir kazan → daha güçlü balonla geri dön. İleride robotlar normal tortuyu işlerken oyuncu yeni bir mağarayı araştırır.

## 03 | Kazı, malzeme ve eleme
Yumuşak zeminlerde serbest kazı; özel kazı alanlarında daha derin kazı. Kazılan yüzey gerçekten değişir, gömülü objeler kademeli görünür. Kaya ve enkaz gibi doğal engeller uygun araç gerektirir. Eserlere yanlış aletle kalıcı hasar verilemez; uyumsuz alet verimsiz veya etkisiz olabilir. Ekipman eskimez.

| İş | Araç ve oynanış |
|---|---|
| Yumuşak tortu | Kürekle küçük darbeler; vakumla sürekli emiş. |
| Hassas temizlik | Fırça veya basınçlı su ile fosil, heykel ve mimariyi açığa çıkarma. |
| Sert katman | Matkapla kaya açma; kepçe ile çakıl/tortu kaldırma. |
| Endüstriyel | Sürülebilir kepçe/buldozer veya robotla geniş alan kazma. |

**Kazı ekipmanı taslağı (ATL-D01.3 prototipi; kullanıcı onayı bekliyor, kesin karar değildir).** Dört el aletinin ayrı amacı vardır:

| Alet | Kullanım | Amaç |
|---|---|---|
| Kürek | Bas: tek darbe; basılı tut: darbeler animasyon döngüsüyle sürer | Hassas, dar ve derin kazı; tortu toplar. |
| Vakum | Basılı tut | Geniş ve hızlı yumuşak kum kazısı; tortu toplar. |
| Basınçlı su tabancası | Basılı tut | Geniş, sığ, yönlü yüzey temizliği; eser ve batık yüzeyini açar. Tortuyu toplamaz, dağıtır. |
| Hidrolik matkap | Basılı tut | Sert katmanı ve kaya engellerini kırar; diğer aletler sert katmanda durur. Moloz toplanmaz. |

Taslak notları: dağıtılan tortu envantere girmez ve eleme ürünü vermez; "envanter dolduğunda kazanılan tortu kaybolmamalı" kuralı toplayan aletler için geçerlidir. Hız, yarıçap ve kapasite prototip test değerleridir.

**Kazı hissi taslağı (ATL-D01.4, kullanıcı onayı bekliyor).** Kazı gerçekçi kum fiziği değil, abartılı ve hızlı Arcade hissi hedefler: her alet zemine kendi şeklini doğrudan basar; tortu litre gibi basit bir oyun birimiyle sayılır. Kürek ritmik dar lokmalar, vakum çok geniş ve hızlı düz tabanlı iz (küreğin birkaç katı), su geniş ve sığ katman soyma, matkap sert zemini çatlak aşamalarıyla karo karo kırar. Kazılmış yüzey doğal yüzeyden ayırt edilir. ATL-D01.5 sonrası kum yüzeyi yumuşak geçişli ve pürüzsüz gölgelidir; kum kısa bir akışla oturur. Sert zemin ve nesneler Low Poly kalır. ATL-D02.0 ile ilk gerçek kazı alanı Coral Gardens'taki Kumlu Gömü Alanı'dır; okyanusun geri kalanı mevcut zemindir. Tüm kazı alanları tek tortu kapasitesini paylaşır. ATL-D02.1 ile gemideki noktada boşaltılan tortu ham tortu deposuna girer; ücretsiz el eleği küçük partileri kısa ve kendiliğinden işler, satın alınabilir yıkama oluğu büyük partiyi tek yüklemeyle işler. Çıkan bakır, gümüş, altın, değerli taş ve küçük eserler terminalde ortak bakiyeye satılır; ham kum satılmaz. Değerler geçici denge hipotezidir.

**Keşif ve kurtarma ekipmanı taslağı (ATL-D03.0, kullanıcı onayı bekliyor).** Metal dedektörü gömülü metale yaklaştıkça sesli ve görsel sinyal verir. Zemin tarayıcı gömülü büyük nesnelerin yaklaşık konumunu, boyutunu ve derinliğini gösterir ama kimliğini söylemez. Manyetik toplayıcı açıktaki küçük metal parçaları çekip toplar. Metal kesici belirlenmiş metal engelleri ve kapalı batık bölmelerini açar. Halatlı çekici ağır nesneleri sınırlı mesafede sürükler, aşırı gerilmede kopar. Satın alma dengesi D03.1'dedir. **ATL-D03.1 (kullanıcı kabulü 02.12.2026):** ana oyunda kürek, vakum, metal dedektörü, el sonarı ve kaldırma balonu kalır; diğer aletler yalnız eğitim alanındadır. Yeni oyuncu teknede 0 parayla başlar, kürekle kazar, tortuyu teknede eler, satar ve vakumu 500'e alır. Ekipman çarkı alet ikonlarıyla açılır, kilitli aletin fiyatını gösterir (değerler TDD §22). **ATL-D03.0.1 eğitim alanı (taslak, kullanıcı onayı bekliyor):** Ayrı bir Ekipman Eğitim Alanı dokuz aleti tabelalı istasyonlarda öğretir; burada oksijen, para ve kapasite sınırsızdır, ilerleme gerçek kayda geçmez. Aletler ekipman çemberiyle (Z basılı tut) veya R döngüsüyle seçilir; HUD seçili aletin amacını ve girdisini, hedefe bakınca ipucunu gösterir. Coral Gardens'ta rehber tabelalar vardır, kaynak kuralları değişmez.

Küçük tortu ve ganimet envantere alınır; büyük yük fiziksel kalır. Envanter dolduğunda kazıdan kazanılan tortu kaybolmamalı. Tortu, doğrudan satılan ana ürün değildir: değerli mineral, mücevher ve küçük eserler eleme ile ayrılır. Örnek kaynaklar bakır, gümüş, altın, kehribar, yakut, zümrüt, elmas, antik sikke. Liste ve nadirlik oranları taslaktır.

Eleme başlangıçta kısa bir manuel etkileşimdir; daha sonra titreşimli elek, tamburlu ayırıcı ve otomatik sistemlerle angarya azalır. Aynı tortudan tekrar ödül çıkmaz. Büyük eserler zeminde fiziksel olarak açığa çıkar ve ayrıca kurtarılır; eleme sonucunda büyük batık oluşmaz.

Büyük keşifler ve kazı izleri kalıcıdır. Belirli kaynak alanları kontrollü yenilenebilir; bu yenilenme açılan yapıyı, geçidi veya fosili tekrar gömmez. Özel bölgeye erişim için gereken kaynaklar tükenip oyuncuyu kilitlememelidir.

## 04 | Kurtarma, satış ve ilerleme
| Yük sınıfı | Örnek / yöntem |
|---|---|
| Küçük | Sikke, yüzük, mineral: envanter. |
| Elle taşınan | Sandık, seramik: basit etkileşim, kapasite kontrolü. |
| Orta | Top, çapa, heykel: uygun balon veya ortak taşıma. |
| Ağır | Motor, büyük heykel: vinç, seçilebilir bağlantı noktaları. |
| Devasa | Batık, denizaltı: çoklu ekipman, engel temizleme, dengeli kaldırma. |

Büyük batıklar parçalara ayrılarak veya bütün halde kurtarılabilir. Her iki yöntem de gerçek seçenek olmalı; bütün kurtarma ile parçalama aynı ödülü iki kez vermemeli. Küçük yükte bağlama basit, büyük yükte nokta seçimi ve kapasite planı anlamlıdır. Fizik eğlence için sadeleştirilir; halat kopması veya ekipman hasarı önerilmez. Tek oyuncu da bütün zorunlu işleri yapabilmelidir.

Teslimat ve satış ayrı adımlardır. Satış terminalinden doğrudan satış veya isteğe bağlı özel sipariş. Siparişin süresiz olması önerilir; fiyat farkı alternatif iş yaratır. Ortak operasyon bütçesi vardır; kişisel para sistemi yok. Ekipman satın alınır, ikinci el fiyatına satılabilir. Kullanılabilir başlangıç seti kaybedilemez. Öneri: yeniden satış alış fiyatından düşük, kritik ekipman satışı ilerlemeyi kalıcı kilitlememeli.

Başta sık ve anlamlı alımlar, sonra daha büyük yatırımlar. Kazanç yolları: tortudan mineral, küçük hazine, büyük kurtarma, isteğe bağlı sipariş ve otomasyon. Fiyatlar, ağırlıklar, kapasiteler ve ölüm cezası oranı dengelenmemiştir; eski P6 fiyatları yalnız referanstır. Para birimi şimdilik soyut oyun parasıdır.

**ATL-D04 büyük kurtarma (taslak, kullanıcı kabulü bekliyor):** Coral Gardens'ta dört sabit operasyon vardır: yarı gömülü gemi topu (tek balon), antik heykel (iki bağlantı, daha güçlü balon gerekir), gömülü batık kargosu (parça parça kurtarılan gemi parçası, sandık ve büyük bronz çan) ve kumla kapalı girişi kazılınca açılan antik oda. Büyük yük önce kazıyla açığa çıkarılır, sonra balonlar bağlanır; kapasiteler toplanır. Ödüller küçük tortu satışından yüksektir ve balon yükseltmesine sebep verir. Değerler TDD §23.

## 05 | Ekipmanlar, gemiler ve otomasyon
| Ekipman ailesi | Önerilen içerik |
|---|---|
| Kazı | Kürek, vakum, matkap, kepçe, buldozer. |
| Hassas işlem | Fırça, basınçlı su tabancası. |
| Keşif | Dedektör, sonar, araştırma drone'u. |
| Kurtarma | Balon, halat, vinç, mıknatıs, metal kesici, kıskaç. |
| Ulaşım/dalış | Scooter, mini denizaltı, tüp, palet, fener, basınç modülü. |
| İşleme/otomasyon | Elek, ayırıcı, pompa, boru, kazıcı ve taşıma robotu. |
| Korunma | Yem/dikkat dağıtıcı ve uzaklaştırıcı ekipman. |

Ekipmanlar parayla alınır; crafting zorunlu değildir. Gelişim tek sıra olmak zorunda değil. Araçlar türüne göre sürülebilir veya uzaktan kontrol edilebilir. Önerilen dört gemi: küçük dalış teknesi → kurtarma teknesi (vinç/elek) → araştırma gemisi (araç ve gelişmiş sonar) → endüstriyel kazı gemisi (ağır vinç ve otomasyon). Yeni gemi satın alınır; gemi sayısı ve kesin donanımı taslaktır.

Otomasyon basit, modüler, fiziksel bağlantılı: kazıcı → pompa → boru → ayırıcı → gemi. Oyuncu makineleri yerleştirir, portları seçer; boru bağlantısı otomatik hizalanır. Elektrik, voltaj, yakıt ve karmaşık üretim tarifleri kapsam dışı. Çevrimdışı üretim yok. Gemi yer değiştirirken kurulu sistemin durumu güvenli biçimde korunmalı; ayrıntısı teknik tasarımda doğrulanır.

Robotlar belirlenen kaynak alanını işler; özel nesne veya yapı ile karşılaşınca ilgili işi durdurup bildirim verir. Büyük keşif, özel bağlantılar ve final oyuncu müdahalesi gerektirir. Otomasyon eski angaryayı azaltır; oyuncuyu yalnızca para sayacı izlemeye bırakmaz.

## 06 | Dünya ve bölgeler
Aynı açık okyanus, özel erişim bölgeleri. Gemide haritadan konum seçilerek otomatik ulaşım; gemi sürmek zorunlu değil. Su altında erişilebilir alanlar arasında serbest hareket. Basınç ekipmanı ve doğal engeller birlikte ilerlemeyi belirler. Bölge isimleri, sayıları ve içerik dağılımı aşağıda öneri olarak verilmiştir.

| Bölge | Ayırt edici oynanış / büyük keşif |
|---|---|
| Sığ sular | Kürek, eleme, ilk gömülü ticaret batığı. |
| Yosun ormanı | Dedektör, hassas kazı, yardımcı canlılar, gömülü yapı. |
| Batık mezarlığı | İç keşif, balon/vinç, büyük yolcu batığı. |
| Fosil vadisi | Hassas temizlik, dev deniz canlısı iskeleti. |
| Kayalık kanyon | Matkap, araç kullanımı, kristal mağarası. |
| Derin mağaralar | Karanlık/dar geçit, uzaktan robot, antik geçit. |
| Antik liman | Büyük kazı, otomasyon, gömülü antik yol. |
| Atlantis | Çok aşamalı operasyon, merkez sarayı. |

Bölgeler doğrusal görev listesi değil; erişim şartını sağlayan oyuncu farklı gelir alanları arasında geçiş yapabilir. Büyük keşiflerin sabit konumları, küçük ganimetlerin değişken dağılımı vardır. İşaretlenen ağır nesneye veya kapalı geçide yeni ekipmanla geri dönmek önemli bir motivasyondur. Bütün okyanusun temizlenmesi zorunlu değildir.

Derinlik, bölge boyutları ve kaynak dağılımı prototip sonrası belirlenir. Gemi seyahatinde güvenli dönüş/oyuncu onayı ve aktif operasyonların korunması önerilir. Boş alanlarda uzun yüzme süreleri yerine anlamlı keşif yoğunluğu hedeflenir.

## 07 | Dalış, canlılar ve ortak oyun
Oksijen, sağlık ve basınç sistemi korunur; gelişmiş ekipmanla yeni derinlikler açılır. Ölümde küçük miktarda ortak para kaybı ve güvenli dönüş. Ekipman ve kalıcı keşif kaybı yok; ayrıca ganimet düşürme cezası önerilmez. Kesinti tek ölüm için bir kez uygulanır, bakiye negatif olmaz. Kesin tutar/üst sınır açıktır.

| Canlı (örnek) | Rol |
|---|---|
| Manta | Binek ve ulaşım. |
| Eğitilebilir köpek balığı | Gömülü nesneleri tespit. |
| Ahtapot | Dar boşluklardan küçük nesne çıkarma. |
| Yunus / kaplumbağa | Keşif yardımı / taşıma (aday içerik). |
| Tehlikeli köpek balığı / müren | Kaçınma, dikkat dağıtma, uzaklaştırma. |
| Denizanası / dev derinlik canlısı | Bölgesel tehlike ve atmosfer (aday içerik). |

Evcilleştirme kısa mini oyunlarla yapılır. Bağ kalıcıdır; canlı türüne göre çağrılır, takip eder, binek olur veya göreve gider. Besleme, bakım ve zorunlu tekrar mini oyunları ana döngü değildir. Tehlikelerden kaçılır veya uzaklaştırıcı ekipman kullanılır, savaş yoktur. Türler ve mini oyun kuralları örnek, biyolojik gerçekçilik iddiası yoktur.

1–4 oyuncu, ortak bakiye ve ortak dünya ilerlemesi. Herkes istediği işi yapabilir; kalıcı sınıf yok. Bir oyuncu kazarken diğeri tarar, vinç kullanır veya keşfeder. Ekipman erişimi ve araç rezervasyonları ortak ekonomiyi adil kullanmalı. Solo oyuncunun zorunlu operasyonları tamamlayabilmesi şarttır. Multiplayer, çekirdek içerik doğrulandıktan sonra geliştirilir.

## 08 | Görsel dil, final ve kabul
Low Poly: belirgin siluetler, okunaklı istasyonlar, sade malzeme paleti, düşük poligonlu modeller. Sığ bölgeler sıcak/aydınlık; derinler soğuk ve karanlık ama etkileşimler okunabilir. Kazı aleti, tortu hareketi, ses, kaldırma balonu ve makine animasyonu fiziksel etkiyi göstermeli. HUD oksijen, envanter, araç kapasitesi ve bağlamsal etkileşimi önceliklendirir. Renk tek bilgi kanalı değildir. V02'de düşen HUD/istasyon okunabilirliği yeni prototipte tekrar test edilir.

Hikâye minimum: kısa çevresel işaretler, haritada görülen konumlar, ortaya çıkan mimari. Uzun günlük zinciri, diyalog ve koleksiyon zorunlu değil. Önemli rota erişimi ekipman ve gerçek keşiflerden gelir.

Final: Atlantis bölgesini bul → belirlenmiş büyük kazı operasyonlarını tamamla → ağır enkazı kaldır ve gerekli geçitleri aç → merkezdeki sarayı görünür hale getir. Bitiş koşulu fiziksel operasyon hedeflerinin tamamlanması ve sarayın açılmasıdır; bütün haritanın kazılması gerekmez. Final ödülü şehrin görünümü ve tamamlanma ekranı; boss veya sonsuz oyun zorunlu değil. Kesin operasyon listesi taslaktır.

Prototip kabulü: oyuncu kazı yapmayı eğlenceli bulmalı; bir sonraki keşfi merak etmeli; yeni alet gerçekten farklı iş açmalı; sıkıldığında başka gelir/keşif yolu olmalı; zemin değişimi gözle görülmeli. Önerilen değerlendirme 1–5 ölçeğinde kazı hissi, keşif merakı, ekipman çeşitliliği, HUD okunabilirliği ve devam etme isteği. Hedef 4/5'e yaklaşmak; kullanıcı testi olmadan başarı iddia edilmez.

Açık kararlar: kesin bölge boyutları/derinlikleri, kaynak yenilenme kuralları, fiyatlar/kapasiteler, gemi ve makine sayısı, canlı türleri, ölüm kesintisi, final hedef listesi, performans/dil/yayın hedefleri. Geliştirme sırası ve teknik doğrulama için eşlik eden TDD v1.0 kullanılır.
