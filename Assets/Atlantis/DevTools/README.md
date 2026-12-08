# Geliştirici Paneli

**Atlantis → Build Developer Build** menüsü `Builds/ATL-DEV01/ProjectAtlantis.exe` dosyasını üretir. Batchmode giriş noktası `-executeMethod Atlantis.DevTools.DeveloperBuild.BuildWindows64`. `Gelistirici_Modu.cmd` oyunu aynı klasördeki `GelistiriciKayit` köküyle başlatır. Unity Editor'de paneli etkinleştirmek için Editor'ü `-atlantisSaveRoot` ve ayrı bir mutlak dizinle aç.

**F10** paneli açar. **F10** veya **Esc** kapatır. Editör ve geliştirici build'i ayrı kayıt dizini ister. Geçerli izole kök olmadan komutlar kilitlenir ve gerçek kayıt açılmaz. Eğitim alanı aynı kök altında kendi dünya kaydını kullanır. Dünya sekmesindeki **Tekneye ışınlan** düğmesi eğitim alanından Mercan Bahçeleri'ne döner.

- **Ekonomi** para, ekipman ve mağaza yükseltmelerini verir.
- **Canlılar** sahipliği ve seviyeleri `GameContent.creatureGrowth` üzerinden yönetir. Sv 4, sahaya bırakma, geri çağırma, konumu sıfırlama ve yoldaşın tortu kontrollerini açar. Eş zamanlı kazı testi için diğer canlı elde seçiliyken kuma nişan al ve sahaya çıkaracağın canlının düğmesini kullan.
- **Oyuncu** oksijen, basınç, ölümsüzlük, tortu ve hareket seçeneklerini değiştirir. Sprintin süre sınırı olmadığı için sprint anahtarı oyun davranışını değiştirmez. Oyuncu seçenekleri sahne değişince sıfırlanır.
- **Dünya** ışınlanma, kazı alanı ve test kaynaklarını yönetir. Gömdüğün test hazinesi o sahne oturumunda kalır. Topladığın ganimet çantaya normal yoldan girer. Mercan Bahçeleri'nde kazı alanını sıfırlamak zemini ve yerel gömüleri geri getirir. Daha önce işlenen tortu ve çantadaki ganimet korunur. Ham tortuyu boşaltmak devam eden eleme partilerini etkilemez.
- **Kayıt** kökü gösterir ve bulunduğun yerden hemen kaydeder. Sıfırlama, ikinci tıklamada açık dünyanın dizinini aynı izole kökte taşır. Taşıma başarısız olursa tekrar deneyebilirsin. Yeni sahne yüklendikten sonra eski dizin temizlenir. Temizlik başarısız olursa günlüğe yazılır ve taşınan dizin kalır.

Kayıt yazıcısı her yazmada yeni bir geçici dosya açar. Kayıt yollarında yeniden ayrıştırma noktalarını, Windows'ta da birden fazla sabit bağlantısı olan dosyaları reddeder. Sabit bağlantı sayısı Windows dışındaki platformlarda denetlenmez.

**Her yeni görev, test için gereken kontrolleri Developer Panel'e ekler.** `DevSession` içinde bir kayıt metodu ekle ve `RegisterCommands` içinden çağır. `Register` ile sekmeyi, etiketi, oyun API'sini çağıran eylemi ve gerekiyorsa `enabled` ile `confirm` koşullarını ver. Oyuncu anahtarları `DevToggle` kullanır. Panelin `TryRun` ve `TrySet` girişleri izole kayıt kontrolünü uygular. Yeni komutlar mevcut oyun otoritelerini ve kayıt olaylarını kullanır.

`Atlantis.DevTools` yalnız `UNITY_EDITOR` veya `ATLANTIS_DEV` ile derlenir. Windows geliştirici menüsü bu sembolü yalnız ilgili build çağrısına ekler.

Unity Test Runner'da `DeveloperConfigurationTests` ve `DeveloperPanelTests` sınıflarını çalıştır. Windows release çıktısının `ProjectAtlantis_Data/Managed` klasöründe `Atlantis.DevTools.dll` bulunmadığını doğrula.

**Atlantis → Build Developer Build (D06.2)** menüsü `Builds/ATL-D06.2/ProjectAtlantis.exe` ve `Canli_Komut_Testi.cmd` üretir. Batchmode giriş noktası `-executeMethod Atlantis.DevTools.DeveloperBuild.BuildWindows64D062`. Başlatıcı, aynı klasördeki `KomutKayit` izole kaydını kullanır.

## Açılışta panel, komut ve ekran görüntüsü

`-atlantisDevPanel economy|creatures|player|world|save`, dünya yüklendikten sonra ilgili sekmeyi açar. `-atlantisDevCommand <id>` tekrarlanabilir ve komutları verilen sırada çalıştırır. İki seçenek de mutlak ve izole bir `-atlantisSaveRoot` ister. Oyun, kayıt dosyalarını salt okunur açar ve komutların değişiklikleri oturum belleğinde kalır.

- `money.add.1000`, `money.add.10000`, `money.add.100000`
- `creatures.crab.unlock` ve `creatures.snail.unlock`
- `creatures.crab.level.1`–`creatures.crab.level.4` ve `creatures.snail.level.1`–`creatures.snail.level.4`. Salyangoz önce açılmalı. Seviye düşürmek için normal panel onayı gerekir.
- `creatures.crab.companion.*` ve `creatures.snail.companion.*` için komut kimlikleri `deploy`, `recall`, `resetPosition`, `fill`, `empty`, `digTogether`. `empty` için panelden ikinci tıklamayla onay verilir.
- `creatures.crab.companion.digAhead` ve `creatures.snail.companion.digAhead` bakış eğiminden bağımsız olarak oyuncunun 3 m ilerisinde kazı emri verir.
- `creatures.crab.companion.lookAt` ve `creatures.snail.companion.lookAt` sahadaki canlıya yaklaşık 3,6 m mesafeden 25° aşağı bakar. Takip veya geri dönüşteki canlı çekim için beklemeye geçer. Başarılı `lookAt` komutundan sonra çekim bu kamera konumunu kullanır.
- `world.teleport.largeDig` ve `world.teleport.deepHoard`

Komut sonucu `[DevMode] command=<id> ok|failed: <sonuç>` biçiminde günlüğe yazılır. Yalnız komut çalıştırıldığında uygulama kendiliğinden çıkar. Başarı kodu `0`, herhangi bir komut başarısız olursa `1`.

Ekran görüntüsü için `-atlantisDevPanel creatures -atlantisCapture devpanel_creatures shot 2 1 -atlantisCaptureFixed` kullan. İsteğe bağlı `shot` sözcüğünü mevcut `<klasör> <fps> <süre>` biçimine çevirdikten sonra kayıt yardımcısı kareleri IMGUI ile birlikte `<izole-kök>/captures/devpanel_creatures/frame_*.png` olarak yazar ve uygulamayı kapatır. `-atlantisCaptureFixed` mevcut sabit kazı kamerasını kullanır.
