# AGENTS.md — Project Atlantis

Bu dosya Codex ve diğer kodlama ajanları için ortak kuraldır. Tasarım kaynakları: `docs/GDD.pdf` (oyun kararları) ve `docs/TDD.md` (teknik kararlar).

## Önce oku

- `docs/TDD.md` ve görevle ilgili GDD bölümünü oku.
- GDD ile TDD çelişiyorsa uygulamayı durdur ve kullanıcıya sor. Kendi yorumunla devam etme.
- Görev ID'si ve kabul kriteri olmadan iş yapma.

## Kapsam

- Yalnızca görev kartında yazan dosyaları değiştir. Görev dışı dosya, sahne veya prefab'a dokunma.
- Yeni paket, bağımlılık veya Unity sürüm değişikliği için önce onay iste.
- GDD onayı olmadan büyük yeni sistem ekleme.

## Unity kuralları

- Proje: Unity 6000.6.5f1, URP. Sürüm değiştirilmez.
- Core ve saf oyun kuralları ayrı assembly definition içinde olur. Unity bileşenleri bunlara bağımlı olabilir; tersi yasak.
- Oyun verisi ScriptableObject içinde tutulur. ScriptableObject runtime save olarak kullanılmaz; değişen durum ayrı nesnelerde tutulur.
- GameObject isimleri kimlik değildir. İçerik ID'leri kalıcı ve sabit olmalı.
- Bir sahne veya prefab aynı anda yalnızca bir ajan tarafından düzenlenir.

## Test

- EditMode: saf kurallar ve veri. PlayMode: sahne, input, collision, kayıt entegrasyonu.
- Her görev kartındaki test komutunu çalıştır. Komut çalıştırılmadan "tamam" denmez.
- Rapor formatı: görev ID, değişen dosyalar, çalıştırılan test komutu, sonuç (PASS / FAIL / NOT_RUN) ve eksikler.
- NOT_RUN bir sonucu PASS gibi raporlama. CI yeşili, manuel oynanış kanıtı değildir.
- Testler izole geçici save kullanır; gerçek kayıt dosyalarına yazma.

## Git

- Küçük commit'ler at; commit mesajında görev ID'si olsun.
- Commit'ten önce `git status` ile kapsam dışı dosya olmadığını kontrol et.
- İzlenen klasörler: `Assets`, `Packages`, `ProjectSettings` ve `.meta` dosyaları. Dışarıda kalanlar: `Library`, `Temp`, `Logs`, `Obj`, `Build`.
- Başkasının değişikliğini silme, geri alma veya üzerine yazma.
- API anahtarı, şifre veya kişisel dosya commit etme.

## Yasaklar

- Test yapılmadan kapsam dışı "tamamlandı" raporu verme.
- Yapay zekâ testi çalıştırmadıysa çalıştırmış gibi rapor verme.
