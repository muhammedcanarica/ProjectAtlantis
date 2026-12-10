# ATL-ART05 · Sinematik karakter seçimi

Unity 6000.6.5f1 ve URP. Açılış sahnesi [CharacterSelection.unity](../Assets/Atlantis/Scenes/CharacterSelection.unity).

## Çalıştırma

1. Windows inceleme build’inin klasöründe **ATL-ART05.cmd** dosyasını çalıştır. Başlatıcı kayıtları build içindeki **TestSaves** klasörüne yönlendirir.
2. Fareyle bir karaktere gel ve tıkla. Klavyede yön tuşları ve Enter, gamepad’de yön tuşları veya sol çubuk ve A kullanılabilir.
3. **Oyuna başla** ile Coral Gardens’ı aç. Diğer karakteri seçip onayladıktan sonra uygulamayı yeniden açarak seçimin saklandığını kontrol et.
4. **Geri dön**, Esc veya gamepad B ile başlık ekranına dön ve **Karakter seç** ile önizlemeyi yeniden aç.

Unity’de **Atlantis → Character Selection → Rebuild Scene** sahneyi proje içindeki kaynaklardan üretir. **Atlantis → Character Selection → Build Windows Review** build’i **Builds/ATL-ART05** altında oluşturur.

## Sahne ve entegrasyon

- Onaylı Keşifçi ve Mercan Bekçisi FBX’leri ile dört atlas haritası karakter başına kaynakla bire bir eşleşir. Her model 19 klibiyle aynı Unity Generic rig akışına bağlanır.
- İki kamera kendi su altı ortamını ve tam vücut karakterini canlı render eder. Çapraz birleştirme, caustics, ışık huzmeleri ve parçacıklar sahnenin parçasıdır.
- Seçim Keşifçi’de Wave, Mercan Bekçisi’nde Cheer oynatır. İki karakterin idle hareketi kendi FBX’inden gelir.
- Seçim **AtlanteanPlayerVisual** üzerinden mevcut oyuncuya, **SaveManager** üzerinden kayıt kökündeki **character-selection.txt** dosyasına aktarılır. Hareket, istatistik ve dünya verisi mevcut oyun akışını kullanır.
- İlk Unity görüntüsünden sonraki düzenlemede çevreyi geriye aldım, isimlerle ayaklar arasına alan bıraktım ve baloncuk yansımalarını netleştirdim.

## Performans

NVIDIA GeForce RTX 3060 Laptop GPU ve Direct3D 11. Ölçüm, Windows’un girdi almayan Codex özel masaüstünde, Mercan Bekçisi seçiliyken yapıldı. Her çözünürlükte yaklaşık yedi saniye örnek alındı. VSync ve FPS sınırı ölçüm sırasında kapatıldı.

| Ekran | Ortalama FPS | p95 kare süresi | Ortalama GPU |
| --- | ---: | ---: | ---: |
| 1920 × 1080 | 460,8 | 2,62 ms | 1,92 ms |
| 2560 × 1440 | 262,1 | 4,35 ms | 3,42 ms |
| 3840 × 2160 | 190,5 | 6,35 ms | 4,30 ms |
| 3440 × 1440 | 210,5 | 5,36 ms | 4,55 ms |

Arayüz ve çıkış çözünürlüğü test edilen ekran boyutunda. Karakter önizlemelerinin iç render yüksekliği 1440 piksele kadar ölçeklenir.

## Doğrulama

Windows inceleme build’inde fareyle hover ve seçim, klavye, gamepad, iki tepki klibi, değiştirilen seçimin yeniden yüklenmesi, iki modelin Coral Gardens’a aktarılması ve önizleme kaynaklarının bırakılması doğrulandı. Kurulum ve görsel kayıtların logları inceleme çıktılarıyla birlikte sunulur.


- EditMode kayıt testleri: 104 geçti, bir bağlantı testi Windows’un sembolik bağlantı oluşturma yetkisi olmadan atlandı (Win32 1314).
- PlayMode kayıt testleri: 9 geçti.
- Grafik sandbox’ında mevcut dünya kaydının yedek dosyasını değiştirme adımı bir erişim uyarısı verdi. Karakter seçimi aynı kökte iki kez onaylandı ve her açılışta son seçim yüklendi.

## Birinci şahıs yüzme

- **Kök neden.** Keşifçi ve Mercan Bekçisi’nin onaylı FBX’lerindeki `Swim` ve `FastSwim` klipleri, yüzen gövdeyi yaklaşık 0,84 m kaldırıp 64° ve 72° öne yatıran bir `Root` pozu içeriyordu. Animator’ın root motion seçeneği kapalıyken de bu kemik hareketi skin’e uygulanıyordu. Oyuncu kamerası kapsülün göz hizasında sabit kalınca gövde ve kıyafet kameranın içinden görünüyordu. Kafa, saç, başlık ve oksijen zarı zaten `AtlanteanHead` katmanına alınıyordu. Kamera hiyerarşisi ile 0,05 m yakın kırpma değerinin ölçümde aynı kaldığı doğrulandı.
- **Poz.** `NerisiMotion`, Animator örneklendikten sonra birinci şahıs yüzme kökünü bağ pozuna yaklaştırır ve dik aşağı bakışta tunik ile yakayı nişan çizgisinden çekilirken botları görünür tutar. Düzeltme animasyon geçişinin iki tarafında çalışır. `DiverViewModel` ardından aynı avuç destek noktalarına mevcut IK çözümünü uygular. Yukarı bakışta canlı ellerin erişebildiği bölgede kalır. Uzun salyangoz kabuğu için görüntünün sağ alt tarafında biraz daha boşluk bırakılır.
- **Üçüncü şahıs.** Binek kamerasında ve inceleme kamerasında FBX’in tam gövde pozu kullanılır. Saç, başlık ve su altındaki baloncuk görünür. İki FBX ve atlaslar kaynakla aynı.

### Yüzme düzeltmesinin doğrulaması

Windows build’i 1600 × 900 ve D3D11 ile, NVIDIA RTX 3060 Laptop GPU üzerinde Codex’in girdi almayan özel masaüstünde çalıştırıldı. Her karakterde 1.532 birinci şahıs ve 150 üçüncü şahıs kare örneği incelendi. Derlenmiş Unity kamerasındaki skin üçgenleriyle nişan ışını, yakın düzlem, avuç teması ve ±85° bakış tarandı. Birinci şahıs örneklerinde nişan çizgisi kesişimi, yakın düzlem kesişimi ve kamera içinde görünür yüzey tespiti olmadı. 83° ve üzerindeki hareket ve bekleme örneklerinde iki bot da kadraja girdi.

- Normal ve hızlı yüzme, yükselme/alçalma, geri ve yana yüzme, yön değiştirme, dik bakış, Sv 1 ve Sv 3 canlı tutuşu, hareketle gerçek kazı ve emiş, su yüzeyi geçişleri ve binme/inme doğrulandı. Ayrı üçüncü şahıs kaydı özgün `Swim` ile `FastSwim` kliplerini gösterir.
- Tam EditMode 428 geçti, 1 sembolik bağlantı testi Windows 1314 nedeniyle atlandı. Hedefli PlayMode 48 test, imleç kilidi testi grafik aygıtlı özel masaüstü tekrarında geçti (toplam 49). Grafik sandbox’ında mevcut dünya kaydının yedekleme adımı erişim uyarısı verebilir.
- Güncel başlatıcı [ATL-ART05.cmd](../Builds/ATL-ART05/ATL-ART05.cmd). İki karakteri sırayla seç, **Oyuna başla** ile gir, `WASD` ile yüz, `Shift` ile hızlan ve fareyle aşağı/yukarı bak. `Space` yükselir, `Ctrl` alçalır. Görsel kanıt [Keşifçi](../Builds/ATL-ART05/SwimReview/Kesifci_Once_Sonra.mp4), [Mercan Bekçisi](../Builds/ATL-ART05/SwimReview/Mercan_Bekcisi_Once_Sonra.mp4) ve [ölçüm özeti](../Builds/ATL-ART05/SwimReview/Audit.json).
