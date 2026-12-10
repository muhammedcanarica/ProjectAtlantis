# ATL-D06.3.1 — ATL-INT01 devir notu

## Yerel commit zinciri

| Commit | İçerik |
| --- | --- |
| 4ca9599 | 26 saniyelik binek demo komutu |
| f8f1123 | Sv 5 tank kontrolü, kamera takibi, ileri ve geri yürüyüş, yerinde dönüş |
| 9529f49 | Kazı geometrisi, debi ve tortu kapasiteleri |
| fceebdf | İnceleme düzeltmeleri ve Büyük Kazı alanında taşmanın kapatılması |
| d517411 | İkinci inceleme, binek hareketi ve denge ölçüm düzeltmeleri |
| fd00821 | Son keside doygunluk bildirimi, aynı kazı alanının parçaları arasında binek geçişi, kuzey şeridi regresyonu ve devir notu |

D06.3.1 dizisi `5e6d02e` sonrasında başlar. Tam fark `git diff --name-status 5e6d02e..main` ile görülebilir. Kullanıcının kabul ettiği Nerisi ve FPS temas zinciri `4a2eb85 → e45239d → e6ba6ff` ve kaynak dalı `feature/atl-art05-character-selection`. Ortak ata `9d552e5`. ATL-INT01 bu atadan başlıyorsa D06.3 test ve doğrulama commitleri `4536353` ile `5e6d02e` de kontrol edilmeli.

## ATL-INT01’de çakışma kontrolü

| Ortak dosya | Birlikte korunacaklar |
| --- | --- |
| `Assets/Atlantis/Player/Runtime/Excavation/ExcavationTool.cs` | D06.3.1 dolu depo mesajı ve D06.2.2 eldeki salyangozun açılış süresi, kısa basışta tek tik ve temas konumu. Binek kazısı kendi zamanlamasını kullanır. |
| `Assets/Atlantis/Scenes/Prototype_CoralGardens.unity` | İki onaylı karakterin prefab referansları ve Büyük Kazı bölgesinde `discardOverflow: 0`. Sahne yeniden üretilirse `CoralGardensExcavationBuilder.cs` aynı taşma ayarını vermeli. |
| `Assets/Atlantis/Tests/PlayMode/EquipmentPlaygroundPlayModeTests.cs` | Üç yönlü, salt okunur önizlemede `SnailDrainsGrainsFromATickThatExhaustsItsTarget` testinde metin çatışması var. Bekleme hesabı hem D06.3.1’in kesirli tik derinliğini hem D06.2.2’nin emiş açılış süresini kapsamalı. Son tikte kumun ağza taşınması ve kısa basış regresyonu korunmalı. |

Entegre sürümde iki karakterle kayıt ve yükleme, binek kamerasından birinci şahsa dönüş, elde tek tık ve basılı emiş, Büyük Kazı’da dolu depo ve tek gram artık boşlukta doygunluk birlikte doğrulanmalı.

## D07 sınırı

Tekne deposu 4.800 L. Sv 5 yengeç 16.000 L, Sv 5 salyangoz 21.000 L taşıyor. Tekne kapasitesi, doğrudan boşaltma ve işleme hızı sonraki lojistik işi için [TDD §32](Project_Atlantis_TDD_v1.0.md) içinde kayıtlı. Entegrasyon mevcut G ile oyuncuya, E ile tekneye aktarım akışını kullanabilir.

## Değişen dosyalar

- `Assets/Atlantis/Content/Data/Creatures/Growth_Crab.asset`
- `Assets/Atlantis/Content/Data/Creatures/Growth_Snail.asset`
- `Assets/Atlantis/Content/Data/Excavation/Tool_Shovel.asset`
- `Assets/Atlantis/Content/Data/Excavation/Tool_Vacuum.asset`
- `Assets/Atlantis/Core/Excavation/ExcavationState.cs`
- `Assets/Atlantis/DevTools/Editor/DeveloperBuild.cs`
- `Assets/Atlantis/DevTools/Runtime/DevCommands.cs`
- `Assets/Atlantis/DevTools/Runtime/DeveloperMode.cs`
- `Assets/Atlantis/DevTools/Runtime/DevSession.cs`
- `Assets/Atlantis/DevTools/Runtime/DevWorld.cs`
- `Assets/Atlantis/DevTools/Tests/PlayMode/DeveloperPanelTests.cs`
- `Assets/Atlantis/Persistence/Runtime/EquipmentPlaygroundRun.cs`
- `Assets/Atlantis/Player/Editor/CoralGardensExcavationBuilder.cs`
- `Assets/Atlantis/Player/Editor/CreatureToolSetup.cs`
- `Assets/Atlantis/Player/Runtime/CreatureCompanion.cs`
- `Assets/Atlantis/Player/Runtime/Excavation/ExcavationSite.cs`
- `Assets/Atlantis/Player/Runtime/Excavation/ExcavationTool.cs`
- `Assets/Atlantis/Player/Runtime/FirstPersonLook.cs`
- `Assets/Atlantis/Presentation/Runtime/CreatureToolVisual.cs`
- `Assets/Atlantis/Scenes/Prototype_CoralGardens.unity`
- `Assets/Atlantis/Tests/CreatureGrowthTests.cs`
- `Assets/Atlantis/Tests/ExcavationTests.cs`
- `Assets/Atlantis/Tests/PlayMode/CoralGardensPlayModeTests.cs`
- `Assets/Atlantis/Tests/PlayMode/EquipmentPlaygroundPlayModeTests.cs`
- `Assets/Atlantis/Tests/PlayMode/ExcavationPlayModeTests.cs`
- `Assets/Atlantis/Tests/PlayMode/SalvagePlayModeTests.cs`
- `docs/ATL-D00_Gecis_Plani.md`
- `docs/ATL-D06.3.1_Entegrasyon_Notlari.md`
- `docs/Project_Atlantis_GDD_v1.0.md`
- `docs/Project_Atlantis_TDD_v1.0.md`

## Bu kapanışın doğrulaması

- Oynanış commit’i `fd00821` için EditMode 429 geçti, 1 sembolik bağlantı testi Win32 1314 nedeniyle atlandı. [XML](../Builds/Reports/D06.3.1/Committed-EditMode.xml)
- Aynı kaynakta paylaşılan PlayMode koşusu 55/55 geçti. Kuzey şeridinde kazarken binek geçişi, son başarılı kesiden sonra doygunluk ve 12 satırlık Büyük Kazı denge raporu geçti. [PlayMode XML](../Builds/Reports/D06.3.1/Committed-PlayMode.xml) · [Denge çıktısı](../Builds/Reports/D06.3.1/Committed-DigBalance.log)
- İlk odaklı koşuda 44/45 geçti. İmleç kilidi vakası UOI_IO=0 özel masaüstünde, RTX 3060 Laptop GPU ve D3D11 ile ayrı koşuda geçti. [İlk PlayMode XML](../Builds/Reports/D06.3.1/Final-PlayMode.xml) · [Özel masaüstü XML](../Builds/Reports/D06.3.1/Final-Cursor.xml)
- Binek dolum süreleri yengeç için 211,9 sn, salyangoz için 184,8 sn. Sv 5 saha modunda iki dolum rotası sonuna ulaşmadı. Ayrı saha vuruşu ve debi örnekleri geçti.
- EditMode Unity 6000.6.5f1 ile `-batchmode -nographics -runTests -testPlatform EditMode`, paylaşılan PlayMode koşusu `-batchmode -runTests -testPlatform PlayMode` kullanılarak çalıştırıldı. Bu sonuçlar D06.3.1 kaynak dalına aittir. Mevcut oynanabilir test build’i önceki `fceebdf` sürümüdür.
