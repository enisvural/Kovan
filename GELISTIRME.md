# Kovan — geliştirme notları

Kovan önce PowerShell ile yazıldı, sonra C#'a taşındı. Bu dosya kodun yapısını, taşımanın durumunu, test ve ölçüm
seçeneklerini anlatır. Kullanım için [README.md](README.md).

## Derleme

Ek kurulum gerekmez. Windows'ta hazır gelen .NET Framework 4.8 derleyicisi kullanılır:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Çıktı: `bin\Kovan.exe`. Ayarları (`settings.json`), `lang-en.json`'u ve günlüğü (`kovan.log`) bir üst klasörden (depo kökü) okur ve yazar.
PowerShell sürümüyle aynı ayar dosyası biçimini kullanır. İkisi aynı anda çalışabilir (farklı tek kopya kilidi).

Not: Bu derleyici yalnızca C# 5 sözdizimini destekler (`$"..."`, `?.`, `=>` gövdeli üyeler yok).
İleride .NET SDK kurulursa modern C# ile, yine net48 hedeflenerek derlenebilir.

## Durum

| Parça | Durum |
|---|---|
| Yerel kod (`src\Native.cs`: pencere, ses, ağ, güç, kabuk simgeleri) | Taşındı |
| Günlük (`src\Log.cs`) | Taşındı |
| Ayarlar (`src\Settings.cs`) | Taşındı |
| Giriş noktası, tek kopya, çökme kaydı, tepsi simgesi (`src\App.cs`) | Tamam |
| Dock: konum, boyut, simgeler, açık uygulamalar, tıklama, sağ tık menüsü, animasyonlar, Sabit/Akıllı/Kenarda (`src\Dock.cs`, `src\Icons.cs`) | Taşındı |
| Dock: buzlu cam, sürükle-bırak sıralama, İndirilenler/grup yığınları, grup yapma (`src\DockMore.cs`) | Taşındı |
| Menü çubuğu: yer ayırma, boyut, etkin uygulama, tepsi/Wi-Fi/ses/pil/saat, yazı rengi, siyah arka plan, bulanıklık (`src\MenuBar.cs`) | Taşındı |
| Menü çubuğu panelleri: ses, saat ve takvim, pil (güç modu, parlaklık), Wi-Fi (bağlan, şifre, kes), sistem tepsisi (`src\Panels.cs`) | Taşındı |
| Notch: kapsül ve MacBook Pro stilleri, açılıp kapanma, medya (kaynak seçimi, kapak, ses), durum, takvim + zamanlayıcı/kronometre, raf (şifreli, sürükle-bırak) (`src\Notch.cs`, `src\Media.cs`) | Taşındı |
| Notch kapalıyken menü çubuğundaki medya/durum/zamanlayıcı/raf öğeleri ve panelleri, ses panelindeki çalan parça | Taşındı |
| Ayarlar penceresi: altı sekme (Notch ayrı sekmede), anında uygulama, Vazgeç, sekme varsayılanları, sürükleyerek sıralama, görev çubuğunu gizleme, Windows ile başlatma (`src\SettingsWindow.cs`, `src\SettingsWindow.xaml`) | Taşındı |
| Menü çubuğu kapalıyken dock'taki menü çubuğu öğeleri (tepsi, Wi-Fi, ses, pil, saat; notch kapalıyken medya, durum, zamanlayıcı, raf), panelleri karonun yanında, Ayarlar'dan sıralama (`src\DockStatus.cs`) | Taşındı |
| Dock düzenleme modu: Ayarlar'dan ayırıcı/boşluk eklenince simgeler kilitlenir, ayırıcı ve boşluklar sürüklenir, X ile silinir; 6 sn boşta kalınca, başka sekmeye geçilince ya da pencere kapanınca biter (`src\DockEdit.cs`) | Taşındı |
| Canlı tema değişimi: Ayarlar'dan ya da Windows'un açık/koyu modu değişince yeniden başlamadan; dock, menü çubuğu panelleri ve notch paneli çevrilir, Ayarlar aynı sekmede yeniden açılır (`src\Theme.cs`) | Taşındı |
| İngilizce arayüz: Ayarlar → Sistem → Dil (Sistem dili / Türkçe / English), yeniden başlamadan; pencereler, menüler, tepsi menüsü, tarih ve yüzde biçimi çevrilir (`src\Lang.cs`, `lang-en.json`) | Taşındı |
| Ekran köşeleri: dört köşede küçük, fareyi geçiren, hep en üstte duran siyah yuvarlak parçalar; Ayarlar → Görünüm'den açılır, yarıçap kaydırıcıyla anında değişir (`src\ScreenCorners.cs`) | Yeni |
| Menü çubuğunun ek öğeleri ve panelleri: hava durumu (Open-Meteo), Bluetooth ve radyolar (WinRT `Windows.Devices.Radios`), uçak modu (belgelenmemiş `IRadioManager` COM; ayarlanıp geri okunur), gece ışığı (CloudStore kaydı), erişilebilirlik, canlı altyazı, mobil etkin nokta (WinRT tethering), yakındaki paylaşım (CDP kaydı), yayınla (Win+K), yansıt (`DisplaySwitch.exe`). İlk kurulum değerleri `SettingsWindow.SeedDefaults` ile yazılır (`src\QuickPanels.cs`) | Yeni |
| Uykudan uyanma: menü çubuğunun ve Sabit moddaki dock'un ayırdığı yer, dock ve notch konumu, buzlu cam, menü çubuğu yazı rengi ve bulanıklığı, takvim yenilenir; Windows ekranı geç düzenleyebildiği için 3 sn sonra bir kez daha (`App.OnResume`) | Taşındı |

Ayar değişiklikleri Kovan kapanıp açılmadan uygulanır. Menü çubuğunu ya da notch'u açıp kapatmak, notch stili, menü çubuğu yüksekliği,
vurgu rengi, sekme sıfırlama ve Vazgeç; menü çubuğu ve notch'u aynı süreçte yeni ayarlarla yeniden kurar, dock ise kapanmadan yerinde
güncellenir (`App.Rebuild`). Ayarlar penceresi açık kalır; yalnızca vurgu rengi ya da tema değişirse aynı sekmede, aynı yerde yeniden kurulur
(sıfırlama onay sormaz, değerler yerinde yenilenir). Yalnızca tepsideki ve Hakkında'daki
"Yeniden başlat" Kovan'ı gerçekten kapatıp açar (`--wait --settings <sekme>`). "Windows açılınca başlat" kısayolu `Kovan C#.lnk` adıyla
PowerShell sürümününkinden ayrı tutulur.

Simge önbelleği PowerShell sürümüyle ortaktır (`%LOCALAPPDATA%\Kovan\icons`).

Dock'un davranışıyla ilgili notlar:

- Açık bir uygulamanın simgesine tıklamak, uygulama öndeyse pencerelerini simgenin üzerine küçültür (Windows'a kabuk kancasıyla,
  `HSHELL_GETMINRECT`, simgenin yeri bildirilir); öndeki değilse öne getirir. Microsoft Store uygulamaları (`WindowsApps`) AUMID ile açılır.
- Ön plandaki uygulama değişince dock baştan kurulmaz, yalnızca noktalar yerinde güncellenir.
- Dock penceresi kenar boyunca şeridi ve iki yanda büyüme payını kapsar; şerit onun içinde kenar boşluğuyla konumlanır. Simgeler
  büyürken ya da şerit biraz uzayıp kısalırken pencere yeniden boyutlanmaz (yalnızca pay yetmezse). Ekranın tamamı kadar
  büyük saydam pencere her karede bütünüyle yeniden çizildiği için kullanılmaz.
- Buzlu cam, simgeler büyürken yenilenmez (arkadaki ekranı yakalayıp bulanıklaştırmak pahalı, animasyonu takıldırıyordu).
  Ölçüm: `--mag-bench <ms>` (eski yöntem, pencere içeriğe göre) ve `--mag-bench-real <ms>` (gerçek yerleşim, ekran dışında)
  imleç simgeler üzerinde geziniyormuş gibi kare sürelerini `kovan.log`'a yazar. Aynı bilgisayarda 4 sn: eski yöntemde 25 ms'yi
  aşan ~60 kare, yenisinde ~8 kare.
- Üzerine gelince yalnızca farenin altındaki simge büyür (Ayarlar → Dock → Üzerine gelince büyüme); dock'un boyu değişmez.
  (Komşuların da büyüdüğü, dock'un uzadığı macOS tarzı denendi, beğenilmedi.) Test: `--mag <sıra>` o simgenin üzerine
  gelinmiş gibi resim alır.
- Kovan açılırken Windows görev çubuğunda sabitlenmiş uygulamalar dock'a eklenir (`src\TaskbarPins.cs`): masaüstü
  uygulamaları `User Pinned\TaskBar` kısayollarından, Store uygulamaları görev çubuğunun kendi listesinden (`Taskband\Favorites`)
  okunur, görev çubuğundaki sırayla son sabitlenmiş uygulamanın arkasına konur. Dock'ta zaten olanlar (aynı ad, yol ya da
  uygulama kimliği) eklenmez. İşlenen her sabit `taskbarImported`'a yazılır: dock'tan kaldırılan bir uygulama bir sonraki
  açılışta geri gelmez; Kovan kapalıyken görev çubuğuna yeni sabitlenen eklenir. Test: `--taskbar-pins` listeyi
  `kovan.log`'a yazar, `--import-taskbar` resim modunda da ekler (ayar dosyasına yazar; yalnızca yalıtılmış kopyada).
- Tam ekran bir uygulama öndeyken dock geçici olarak Kenarda gibi davranır, notch gizlenir (büyütülmüş pencere tam ekran sayılmaz).
- Çalışma alanı her saniye Windows'tan okunur; Sabit'ten Kenarda'ya geçişte dock artık ayrılan yer kadar yukarıda kalmaz.
- Çöp kutusunun boş/dolu durumu saniyede bir kontrol edilir.
- Windows görev çubuğu Kovan açıkken her zaman gizlidir (C# sürümünde `hideTaskbar` ayarı ve Ayarlar'daki seçenek yok).
  Windows çubuğu gösterirse (ör. otomatik gizleme açıkken fare ekranın kenarına gidince) Gezgin'in pencere olayıyla
  (`EVENT_OBJECT_SHOW`) anında yeniden gizlenir; Gezgin yeniden başlarsa kanca yenilenir. Kovan kapanınca çubuk ve
  otomatik gizleme eski haline döner. Kovan'dan çıkmak için dock'taki Başlat düğmesine sağ tıklanır.

Çalan medya: yeni çalmaya başlayan kaynak (ör. Spotify çalarken Brave'de başlatılan video) seçili kaynak olur; çalma durumu değişince
Windows'un olaylarıyla hemen yeniden sorgulanır (`build.ps1` bunun için `System.Runtime.WindowsRuntime` başvurularını da ekler).

Test için dock ekrana konmadan kurulup resmi kaydedilebilir:

```powershell
bin\Kovan.exe --shot C:\yol\dock.png
bin\Kovan.exe --shot C:\yol\dock.png --stack downloads C:\yol\yigin.png
bin\Kovan.exe --shot C:\yol\dock.png --panels
```

`--shot` çalışmaları Kovan açıkken de yapılabilir (tek kopya kilidine takılmaz, ekrana bir şey koymaz).

Notch'un resimleri her `--shot` çalıştırmasında `dock-notch-*.png` olarak kaydedilir.
Çalan medya Windows Runtime ile okunur (`C:\Windows\System32\WinMetadata` içindeki hazır `.winmd` dosyaları; ek kurulum gerekmez) ve arka planda sorgulanır, arayüz beklemez.

`--settings-shot` (ör. `bin\Kovan.exe --shot C:\yol\dock.png --settings-shot`), Ayarlar penceresinin her sekmesini `dock-settings-<sekme>.png` olarak kaydeder (ayar dosyasına yazmaz). `--settings-w <genişlik>` eklenirse pencere o genişlikte çizilir (en az 720); boyutlandırılabilir pencerenin dar / geniş düzenini denemek için. Ayarlar penceresinin son boyutu `settings.window.txt`'de (`1000x600` biçiminde) saklanır; `--size-roundtrip` bu dosyaya yazıp geri okur ve sonucu `kovan.log`'a yazar.

`--tick-bench <tekrar>` (ör. `bin\Kovan.exe --shot C:\yol\dock.png --tick-bench 50`), dock / menü çubuğu / notch zamanlayıcı parçalarının, ses-pil-ağ okumalarının ve cam bulanıklığının (eski tam boy ile yeni küçült-bulanıklaştır yöntemi) çağrı başına süresini `kovan.log`'a yazar; ayrıca Kovan klasörüne duvar kağıdından `blur-dock-eski/yeni.png` ve `blur-panel-eski/yeni.png` karşılaştırma resimlerini kaydeder.

`--menu-real` (resim modu değil, Kovan gerçekten açılır): birkaç saniye sonra dock'taki ilk simgenin sağ tık menüsünü kodla açar, hesaplanan yeri ve menü penceresinin ekrandaki yerini `kovan.log`'a yazar, sonra Kovan'dan çıkar. WPF bazen menü penceresini sol üst köşede (0,0) bırakıyordu; `FixMenuPos` bunu düzeltir ve günlüğe `Menu yeri duzeltildi` yazar.

`--lang-flip`, paneller eski dille kurulduktan sonra canlı olarak öteki dile geçer; resimler ondan sonra alınır (ayar dosyasına yazmaz).

`--theme-flip`, paneller eski temayla kurulduktan sonra canlı olarak ters temaya geçer; resimler ondan sonra alınır (ayar dosyasına yazmaz).

`--resume`, resimlerden önce uykudan uyanılmış gibi her şeyi yeniler (ayar dosyasına yazmaz).
`--group`, dock'un grup yapma çubuğunun resmini `dosya-group.png` olarak kaydeder.
`--rebuild [--set anahtar=değer ...]`, resimlerden önce ayar değişikliğindeki gibi dock, menü çubuğu ve notch'u yeniden kurar; `--set` bellekteki ayarı değiştirir (dosyaya yazmaz).
`--reset-tab <sekme>`, o sekmeyi onay sormadan ilk kurulum değerlerine döndürür. Ayar dosyasına yazar; yalnızca yalıtılmış bir kopyada kullan.

`--dock-edit`, dock'un resmini düzenleme modundayken kaydeder (ayar dosyasına yazmaz).

`--panels`, menü çubuğu panellerinin (tepsi hariç) resimlerini `dock-sound.png`, `dock-clock.png`, `dock-quick.png`, `dock-wifi.png` olarak kaydeder.

Ölçüm (aynı bilgisayar):

| | PowerShell | C# |
|---|---|---|
| Dock'un kurulması | ~670 ms | ~250 ms |
| Açılıştan ilk görüntüye | ~4 sn (tüm Kovan) | ~0,45 sn (yalnızca dock) |
| Bellek | ~240 MB (tüm Kovan) | ~72 MB (yalnızca dock) |
