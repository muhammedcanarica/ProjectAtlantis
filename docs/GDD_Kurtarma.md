# Project Atlantis — Kurtarma Oyunu Tasarım Notları (GDD eki)

> **27.11.2026:** Yeni ana tasarım `docs/Project_Atlantis_GDD_v1.0.md` ve `docs/Project_Atlantis_TDD_v1.0.md`. Bu belge tarihsel referanstır; çelişen konularda v1.0 geçerlidir. Geçiş: `docs/ATL-D00_Gecis_Plani.md`.

Sürüm: P6 (26.11.2026). `docs/GDD.pdf` güvenli biçimde düzenlenemediği için yeni tasarım yönü ve P1–P6 kararları burada, sürümlü Markdown olarak tutulur. Çelişkide bu belge ve `docs/TDD.md` §14–§16 geçerlidir. Kaynak: Project_Atlantis_Yeni_Oyun_Tasarimi.md (kullanıcı, 26.11.2026).

## 1. Oyun özü

Co-op artımlı deniz kurtarma simülasyonu. Ana döngü:

**Tara → Bul → Kaz veya kurtar → Taşı → Sat → Geliştir → Yeni keşif yap**

Ekonomi döngüsü tekrar edilebilir; Atlantis hikâye döngüsü sonlu ve aşamalıdır. Hikâye ipuçları satılamaz ve para ile hızlandırılamaz.

## 2. Kurtarma yöntemleri

| Yöntem | Örnek | Koşul |
| --- | --- | --- |
| Envanter | Sikke, hurda, antik yüzük | Çantada yer |
| Fiziksel taşıma | Hazine sandığı (30 kg) | Taşıma kapasitesi ≥ ağırlık |
| Ortak taşıma | Ağır metal (80 kg), gemi parçası (120 kg) | Dalgıçların kapasitesi toplanır |
| Kaldırma balonu | Antik heykel (400 kg), bronz top (650 kg) | Balon kapasitesi ≥ ağırlık; yüzeyde herkes çekebilir |
| Kazı | Gömülü ganimet ve tablet | Metal dedektörüyle yer bulunur, kazıyla çıkarılır |

## 3. Ekonomi (P6 dengesi — prototip, oyuncu testiyle kesinleşmedi)

Kurallar: küçük ganimet başlangıç gelirini sağlar ama taşımayı gereksiz kılmaz; ağır ve balonlu yükler yatırımı geri öder; nadir gömülü bulgular keşif heyecanı verir; her ücretli yükseltme önceki seviyenin yapamadığı bir kurtarmayı açar; oyuncu ekonomik olarak kilitlenmez (başlangıç ekipmanı ücretsizdir, kamp önü alanı tek başına ilk yükseltmeyi öder, 7 nokta 90 sn'de yenilenir).

### Ganimet değerleri

| Ganimet | Ağırlık | Yöntem | Eski | Yeni | Gerekçe |
| --- | ---: | --- | ---: | ---: | --- |
| Altın sikke | 0,1 kg | Envanter | 150 | 25 | Anında toplanan sikke sandıktan değerliydi; taşımayı anlamsızlaştırıyordu. |
| Hurda metal | 5 kg | Envanter | 8 | 10 | Üretim malzemesi; küçük gelir. |
| Hazine sandığı | 30 kg | Taşıma | 100 | 120 | İlk anlamlı kazanç; 4 sikkeden fazla. |
| Ağır metal parçası | 80 kg | Ortak / Taşıma II | 200 | 220 | Taşıma II'yi (200) bir seferde öder. |
| Antik heykel | 400 kg | Balon II | 500 | 700 | Balon II (350) yatırımını iki kat öder. |
| Ağır gemi parçası | 120 kg | Ortak / Taşıma III | 320 | 380 | Batıkta Taşıma III hedefi. |
| Antik yüzük | 0,05 kg | Kazı + envanter | 250 | 250 | Nadir gömülü bulgu, keşif ödülü. |
| Küçük hazine sandığı | 15 kg | Kazı + taşıma | 180 | 100 | Kazı + taşıma emeğine oranlandı. |
| Antik seramik | 8 kg | Kazı + taşıma | 120 | 110 | — |
| Bronz gemi topu (yeni) | 650 kg | Balon III | — | 1100 | Balon III'ün açtığı ilk kurtarma. |

### Ekipman fiyatları

| Ekipman | Etki (I / II / III) | Eski fiyat | Yeni fiyat |
| --- | --- | --- | --- |
| Taşıma ekipmanı | 50 / 100 / 200 kg | 0 / 200 / 750 | 0 / 200 / 600 |
| Kaldırma balonu | 150 / 500 / 1000 kg | 0 / 350 / 1250 | 0 / 350 / 1000 |
| Palet | x1 / x1,25 hız | 0 / 250 | 0 / 200 |
| Oksijen tüpü | 120 / 160 sn | 0 / 300 | 0 / 250 |
| Envanter | 12 / 24 yuva | 0 / 200 | 0 / 150 |
| Sonar | 40 / 100 / 200 m | 0 / 400 / 1200 | 0 / 300 / 900 |
| Metal dedektörü | 8 / 16 m | 0 / 300 | 0 / 200 |
| Kazı ekipmanı | El küreği 1 / Kum pompası 3 iş | 0 / 250 | 0 / 200 |

Diğer değerler: yeniden doğma 120 → 90 sn (nokta başına tek nesne, 25 m içinde dalgıç varken doğmaz), sonar bekleme 3 sn, kazı işi 2–6 hamle. Tüm değerler ScriptableObject verisidir (`Content/Data/Salvage`, `Content/Data/Upgrades`) ve Inspector'dan değişir; spawn süresi sahnedeki `SalvageSpawnPoint` bileşenindedir.

İlerleme örneği (yalnız oynanışla): kamp önü 4 sikke + 1 sandık = 220 → Taşıma II → ağır metal 220 → Sonar II veya Balon II; batık ve gömü alanı yaklaşık 3.000+; kalan yükseltmeler yenilenen ganimetle tamamlanır.

## 4. İlk oyuncu deneyimi — operasyon hedefleri

Sıra bağlayıcı değildir; ekranda yalnız ilk tamamlanmamış hedef kısa bir satırla görünür, hedefler oyunu kilitlemez ve Duraklat → "Öğreticiyi atla" ile gizlenir. Eski kayıtlarda hedefler mevcut ilerlemeden çıkarılır.

1. Yüzmeye başla · 2. Küçük bir ganimet topla · 3. Bir sandığı tut · 4. Yükü tekneye teslim et · 5. Ganimetini sat · 6. İlk yükseltmeni al · 7. 80 kg üzeri bir yük kurtar · 8. Sonarla bilinmeyen bir sinyal bul · 9. Batığı keşfet · 10. İlk Atlantis ipucunu bul

Sonrasında harita günlüğündeki "Aktif hedef" ipucu zincirini gösterir.

## 5. Eski sistemlerin yeni döngüdeki yeri

| Sistem | Karar |
| --- | --- |
| Crafting (tezgâh) | Korunur. Çanta genişletme (20) ve Derinlik modülü I (180 sn, 80 m) mağazayla çakışmaz: uygulanan değer her zaman en büyüğüdür; Derinlik modülü güvenli derinliği artıran tek yoldur. |
| Kamp bankası | Korunur; bankadaki sikke/yüzük satış terminalinden satılabilir. |
| Tümünü sat | Tarif malzemesi olan eşyaları (hurda vb.) satmaz; bunlar kendi satırından bilinçli satılır. |
| Mağara/tablet keşfi, vatoz ve köpek balığı | Yan keşif olarak korunur. Coral Gardens'ta eski yaratık öğreticisi ve "sefer sonucu" penceresi gösterilmez (Test_Traversal'da aynen çalışır). Harita günlüğünde "Yan keşifler (köpek balığı sonarı)" başlığıyla ayrılır; yeni Atlantis zinciri ayrı listelenir. |
| Köpek balığı sonarı | Tek sonar tuşu: sonarlı köpek balığı 30 m içindeyse tuş onu, değilse el sonarını tetikler. Köpek balığı ayrıca Q komut menüsünden taranabilir. |
| Ücretsiz ekipman | Normal sahnede yok; sabit kapasiteli balon rafı yalnız test/geliştirme içindir. |

## 6. Açık tasarım kararları

Fiyat ve değerler oyuncu testinden sonra yeniden ayarlanacak. Oyuncu sayısı, harita boyutu, batık modelleri, ses tasarımı ve Atlantis'in sonraki bölümleri açıktır.
