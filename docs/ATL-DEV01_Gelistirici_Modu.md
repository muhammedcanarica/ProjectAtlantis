# ATL-DEV01 · Geliştirici Modu kullanım kılavuzu

Manuel testte para kazanma, ekipman satın alma ve bölgeler arası yolculuk yapmadan her özelliği denemek için oyun içi geliştirici paneli. Teknik ayrıntı: TDD §28, kod ve komut ekleme düzeni: `Assets/Atlantis/DevTools/README.md`.

## Başlatma

1. Geliştirici build'i yoksa Unity'de **Atlantis → Build Developer Build** (batchmode: `-executeMethod Atlantis.DevTools.DeveloperBuild.BuildWindows64`). Çıktı `Builds/ATL-DEV01/ProjectAtlantis.exe`.
2. `Builds/ATL-DEV01/Gelistirici_Modu.cmd` çalıştır. Oyun, aynı klasördeki `GelistiriciKayit` izole kaydıyla açılır. Gerçek kaydın (`AppData/LocalLow/.../saves`) yüklenmez ve değişmez.
3. Oyunda **F10** paneli açar; **F10** veya **Esc** kapatır. Panel açıkken fare serbesttir ve oyun girdileri durur.

Unity Editor'de panel yalnız Editor `-atlantisSaveRoot <ayrı mutlak klasör>` ile açıldığında komut çalıştırır; izole kök yoksa komutlar kilitlidir.

## Sekmeler

| Sekme | Ne yapar |
|---|---|
| Ekonomi | +1.000 / +10.000 / +100.000 para, özel miktar, bakiyeyi sıfırla (onaylı), tüm ekipmanları aç, tüm yükseltmeleri en yüksek seviyeye çıkar (mağazayla aynı yan etkiler ve hedef). |
| Canlılar | Her canlı için ücretsiz aç, Sv 1–3 doğrudan seç, − / + (düşürme onaylı). Model, animasyon, HUD, çark ve gerçek kazı değerleri anında güncellenir. Yeni canlı türleri ve seviyeler veriden otomatik eklenir. |
| Oyuncu | Sınırsız oksijen, sınırsız sprint (sprintin zaten süre sınırı yok; anahtar bilgi amaçlı), basınç hasarı bağışıklığı, ölümsüzlük, sınırsız tortu kapasitesi, noclip (yüzme kontrolleri + Space / Ctrl), yüzme hızı çarpanı ×0,5–×5. Kapatınca normal davranış döner; seçenekler sahne değişince sıfırlanır. |
| Dünya | Işınlan: tekne, büyük kazı alanı, derin hazine (gömülüyken kumun üstüne, açığa çıkınca hazineye; teslim edildiyse kapalı), eğitim alanı. Kazı alanını başlangıç durumuna döndür (onaylı). Test minerali / tortu / hazine oluştur. Tortu deposunu doldur / boşalt (boşaltma onaylı). |
| Kayıt | İzole kök yolu, şimdi kaydet, test kaydını sıfırla (onaylı; dünya klasörü önce taşınır, sahne yüklenemezse geri alınır). |

## Otomasyon (görüntü ve hızlı deneme)

- `-atlantisDevPanel economy|creatures|player|world|save`: açılışta paneli o sekmede açar.
- `-atlantisDevCommand <id>` (tekrarlanabilir): `money.add.1000|10000|100000`, `creatures.crab.unlock`, `creatures.snail.unlock`, `creatures.<tür>.level.1..3`, `world.teleport.largeDig`, `world.teleport.deepHoard`. Sonuç `[DevMode] command=<id> ok|failed`.
- Her ikisi izole kök ister ve kayıt dosyalarını salt okunur açar.

## Güvenlik

- Geliştirici kodu ayrı `Atlantis.DevTools` derlemesindedir; yalnız Editor'de veya `ATLANTIS_DEV` sembolüyle derlenir. Normal yayın build'inde `Atlantis.DevTools.dll` yoktur.
- Komutlar yalnız izole kayıt kökünde çalışır; gerçek kayda yazmaz.
- Yıkıcı işlemler ikinci tıklamayla onay ister.

## Geliştirme standardı

Her yeni görev, kendi özelliğini test etmek için gereken kontrolleri Developer Panel'e ekler (`DevSession.RegisterCommands` içinde bir kayıt metodu). Yol haritası ve TDD §28 bu kuralı içerir.
