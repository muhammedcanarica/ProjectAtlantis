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
