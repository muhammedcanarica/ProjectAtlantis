# CLAUDE.md — Project Atlantis

Project Atlantis, Unity 6 ve C# ile geliştirilen bir PC oyunudur.

## Kaynaklar

- Ortak kodlama kuralları: `AGENTS.md`. Önce bu dosyayı oku.
- Oyun kararları: `docs/GDD.pdf`.
- Teknik kararlar ve görev kartları: `docs/TDD.md`.

## Claude'un rolü

- Teknik plan, review ve doğrulama yapılır.
- Uygulama Codex'e verilen görev kartlarıyla yapılır. Claude kendi uygulamasını yapacaksa yalnızca görev kartında yazan kapsamı değiştirir.
- Görev kartı olmadan dosya değiştirilmez.

## Çalışma kuralları

- Her görevin tek bir yazan ajanı olur. Diğer ajan yalnızca okur ve review yapar.
- Unity sahnesi veya prefab'ı aynı anda iki ajan tarafından düzenlenmez.
- GDD ile TDD çelişirse uygulamayı durdur, kullanıcıya sor.
- Her sonuç raporu şu formatta olur: görev ID, değişen dosyalar, test komutu, sonuç (PASS / FAIL / NOT_RUN), eksikler.
