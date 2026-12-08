# Kovan 🍯

> **English:** Kovan is a macOS-style **menu bar, notch and dock** for Windows 10/11, inspired by
> [Nectar](https://github.com/kua8/Nectar). It is written in C# (WPF, .NET Framework 4.8) and needs **no installation**:
> the compiler that ships with Windows builds it on first run. Download the folder, double-click `Start-Kovan.vbs`
> (or `Start-Kovan.cmd` if VBScript is not available). Settings and *Quit* are in the right-click menu of the
> dock's Start button. The interface is in Turkish and English (it follows the Windows language).
> See *Requirements* and *First run* below.

Windows için Nectar'dan esinlenen bir **menü çubuğu, notch ve dock** uygulaması. C# (WPF, .NET Framework 4.8) ile
yazılmıştır ve kurulum gerektirmez: ilk açılışta Windows'ta zaten bulunan derleyiciyle kendiliğinden derlenir.

## Gereksinimler / Requirements

- Windows 10 (1903 ve sonrası) veya Windows 11. En iyi görünüm Windows 11'de; Windows 10'da simgeler Segoe MDL2 yazı tipiyle çizilir.
- .NET Framework 4.8: Windows 10 1903+ ve Windows 11'de hazır gelir. Visual Studio ya da .NET SDK gerekmez.
- Yönetici izni gerekmez.

## Çalıştırma / First run

1. Klasörü indir (GitHub'da **Code → Download ZIP**) ve kalıcı bir yere çıkar (örneğin `Belgeler\Kovan`).
   *İndirilenler* klasöründe bırakma.
2. İnternetten inen dosyaları Windows engelleyebilir. Klasörde bir kez şunu çalıştır:
   ```powershell
   Get-ChildItem -Recurse | Unblock-File
   ```
3. `Start-Kovan.vbs` dosyasına çift tıkla. İlk seferde Kovan birkaç saniyede derlenir (`bin\Kovan.exe`), sonra açılır.
   VBScript'in kaldırıldığı Windows sürümlerinde `Start-Kovan.cmd` kullan.
4. Kovan açıkken Windows görev çubuğu gizlenir. **Ayarlar** ve **Kovan'dan çık** için dock'taki Başlat düğmesine sağ tıkla.
   Kovan kapanınca görev çubuğu geri gelir.

Elle derlemek istersen:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Ayarlar (`settings.json`), raf (`shelf.dat`) ve günlük (`kovan.log`) Kovan klasöründe tutulur ve GitHub'a yüklenmez
(`.gitignore`). Uygulama simgeleri `%LOCALAPPDATA%\Kovan\icons` klasöründe önbelleğe alınır.

Güncellemek için yeni sürümü aynı klasöre çıkar (ayar dosyaların korunur) ve Kovan'ı `Start-Kovan.vbs` ile yeniden aç:
kod değiştiyse kendiliğinden yeniden derlenir.

## Özellikler

**Notch (ekranın üst ortası, isteğe bağlı)** – tam siyah, gölgesiz. Ayarlar → Notch'tan iki görünüm seçilir:
- **Kapsül** (varsayılan): menü çubuğunun ortasında yüzen küçük yuvarlak siyah kapsül.
- **MacBook Pro çentiği**: ekranın üst kenarına yapışık, alt köşeleri yuvarlak çentik.

Üzerine gelince yaylanarak açılır, tekerlekle paneller arasında geçilir:
- **Medya** – çalan parça, albüm kapağı, kapsül düğmeler (5 sn geri / oynat-duraklat / 5 sn ileri); yanında kapsül içinde
  geçen süre (tıklayınca kalan süre) ve tıklanıp sürüklenebilen izleme çubuğu; sekme simgeleriyle aynı satırda, en sağda yatay ses çubuğu (sağında yüzde değeri) ve sessiz düğmesi. Birden fazla oynatıcı varsa kaynak değiştirilebilir;
  yeni çalmaya başlayan kaynak kendiliğinden seçilir.
- **Durum** – işlemci, bellek, disk, pil, ping, açık kalma süresi.
- **Takvim** – aylık takvim, hazır ayarlı zamanlayıcı ve kronometre. Süre dolunca notch açılır ve ses çalar.
  Sürenin yanındaki yukarı / aşağı oklarla 1'er dakika eklenir / çıkarılır (basılı tutunca hızlanır); kalem düğmesiyle
  ya da süreye tıklayarak dakika yazılır (yalnızca rakam).
- **Raf** – notch'a dosya veya metin sürükle bırak, sonra istediğin yere geri sürükle (en fazla 10 öğe).
- Tam ekran uygulamalarda notch gizlenir.
- **Notch kapalıyken** bu özellikler menü çubuğunda (menü çubuğu da kapalıysa dock'ta) simge olarak durur;
  tıklayınca aynı içerik simgenin yanında bir panelde açılır. Her simge ayrı ayrı açılıp kapatılabilir.

**Menü çubuğu (ekranın üstü)**
- Solda etkin uygulamanın adı; sağda sistem tepsisi, Wi-Fi, ses, pil, tarih ve saat. Her biri Kovan'ın kendi panelini açar.
- Yazı ve simge rengi arkadaki duvar kağıdına göre kendiliğinden değişir. İstersen yarı saydam siyah arka plan
  ve buzlu cam bulanıklığı açılır; koyuluk ve bulanıklık kaydırıcıyla ayarlanır.
- **Boyut** %80 – %150 arası ayarlanır.
- Ekranın üstünde kendine yer ayırır; ekranı kaplayan pencereler menü çubuğunun altından başlar.
- **Ek öğeler:** hava durumu, Bluetooth, uçak modu, gece ışığı, erişilebilirlik, canlı altyazı, mobil etkin nokta,
  yakındaki paylaşım, yayınla (cast) ve yansıt (project). Her biri Ayarlar → Notch ve Araçlar → Araçlar → Menü araçları'ndan açılıp kapatılır ve tutamaçtan (≡) sürüklenerek sıralanır. Sistem tepsisi, Wi-Fi, ses, pil ve saat de aynı listededir; istenirse gizlenebilir. Göz simgesi kapatılan öğeler menü çubuğunda yuvarlak ok simgesinin (dolu daire, içinde sola bakan oyuk ok) içinde toplanır; simgenin üzerine gelince simge sola kayar. Simgelerin arasına dock'taki gibi ayırıcı çizgi ve boşluk da eklenebilir (Notch ve Araçlar → Ayırıcılar ve boşluklar) ve gizli öğeler belirir
  (ilk kurulumda hava durumu ve Bluetooth açık); menü çubuğu kapalıyken dock'ta durur.
- **Öğelerin sırası:** menü çubuğundaki ve dock'taki öğeler (tepsi, medya, durum, zamanlayıcı, raf, ek öğeler, Wi-Fi, ses, pil, saat)
  aynı sırayı kullanır. Ayarlar'ın Notch sekmesi açıkken (notch kapalıysa) öğeler vurgulanır ve doğrudan menü çubuğunda ya da
  dock'ta fareyle sürüklenerek yer değiştirir.

**Paneller (macOS tarzı)**
- **Sistem tepsisi** – arka planda çalışan uygulamaların tepsi simgeleri; sol tık uygulamanın kendi tıklaması, sağ tık menüsü.
- **Wi-Fi** – bağlı ağ, bilinen ve diğer ağlar; tıkla bağlan, şifre gir, bağlantıyı kes; Wi-Fi aç/kapat.
  Windows 11'de yakındaki ağları listelemek için konum izni açık olmalı.
- **Ses** – seviye kaydırıcısı, sessize alma, çıkış aygıtı seçimi, çalan parça.
- **Pil** – yüzde, kalan süre, güç modu (Verimli / Dengeli / Performans), parlaklık.
- **Saat** – canlı saat, aylık takvim, gün bilgisi; sabit tarihli resmi tatiller işaretlidir.
- **Hava durumu** – anlık sıcaklık, hissedilen, nem, rüzgâr ve 6 günlük tahmin (Open-Meteo, API anahtarı gerekmez).
  Şehri panelden arayıp seçersin; menü çubuğunda simge ve sıcaklık görünür, 20 dakikada bir yenilenir.
- **Bluetooth** – aç/kapat, eşleştirilmiş cihazlar ve bağlı olup olmadıkları, cihaz ekleme.
- **Uçak modu** – aç/kapat; Wi-Fi ve Bluetooth'u ayrı ayrı açıp kapatma.
- **Gece ışığı** – aç/kapat (Windows ayarlarından bir kez açılmış olmalı).
- **Erişilebilirlik** – büyüteç, ekran okuyucu, renk filtreleri, ekran klavyesi, yapışkan tuşlar.
- **Canlı altyazı** – Windows'un canlı altyazısını aç/kapat.
- **Mobil etkin nokta** – aç/kapat, ağ adı, şifre (göster/gizle), bağlı cihaz sayısı.
- **Yakındaki paylaşım** – kapalı / yalnızca cihazlarım / yakındaki herkes.
- **Yayınla** – kablosuz ekran arama (Win + K). **Yansıt** – yalnızca bilgisayar ekranı / çoğalt / genişlet / yalnızca ikinci ekran.

**Dock**
- Ekrana sığmayınca (çok öğe varken) dock bütün öğeleri kapsayacak kadar kendiliğinden küçülür; yer açılınca ayarlardaki boyuta döner.
- Sabitlenmiş uygulamalar ve açık pencereler, Windows'taki kendi simgeleriyle. İlk açılışta Windows görev çubuğuna
  sabitlenmiş uygulamalar dock'a eklenir.
- Tıkla: aç / öne getir / küçült. Orta tık: yeni pencere. Sağ tık: pencere listesi, sabitle/kaldır, kapat.
- Dock'a `.exe` / `.lnk` / dosya sürükleyerek sabitle; simgeleri sürükleyerek sırala.
- **Buzlu cam arka plan**, üzerine gelince büyüme, açılıp kapanma animasyonları.
- Başlat düğmesi, Geri Dönüşüm Kutusu, **İndirilenler** yığını (simge ya da liste), isteğe bağlı Kovan ayarları düğmesi.
- **Gruplar:** birkaç uygulamayı tek simgede topla; tıklayınca bir pencerede açılır.
- **Ayırıcı ve boşluk** ekle; düzenleme modunda sürükle, X ile sil.
- **Konum:** altta, solda, sağda ya da (menü çubuğu kapalıyken) üstte; kenar boyunca yeri ve kenara uzaklığı ayarlanır.
- **Görünürlük:** Sabit (kendine yer ayırır), Akıllı (bir pencere üstüne gelince gizlenir), Kenarda (fare kenara gelince görünür).
- Tam ekran bir uygulama öndeyken dock geçici olarak gizlenir.
- **Menü çubuğu kapalıyken** menü çubuğunun öğeleri dock'ta, Geri Dönüşüm Kutusu'nun yanında bir kapsülde durur;
  panelleri dock'un yanında açılır.

## Ayarlar

Dock'taki Başlat düğmesine sağ tıkla → *Kovan ayarları…*. Sekmeler: **Menü Çubuğu, Notch, Dock, Görünüm, Sistem, Hakkında**.
Her değişiklik hemen uygulanır, kaydetmeye gerek yoktur; *Vazgeç* pencere açıldığındaki ayarlara döner.
Her sekmenin altında *Ayarları Sıfırla*, *Varsayılan Olarak Ayarla* ve *Varsayılana Dön* düğmeleri vardır (yalnızca o sekmeyi etkiler).
**İlk kurulum ayarları** (ilk açılışta ve *Bütün ayarları sıfırla* ile dönülen): ekran köşeleri yuvarlak, notch kapsül,
tema Windows temasıyla aynı; öğelerin sırası soldan sistem tepsisi, medya, durum, zamanlayıcı, raf, hava durumu, Bluetooth,
Wi-Fi, ses, pil, tarih ve saat. Var olan ayarlar güncellemeyle değişmez.

- **Görünüm → Tema:** Siyah, Beyaz, Siyah / Beyaz otomatik ya da Windows temasına uy. Tema ve vurgu rengi yeniden başlamadan değişir.
- **Görünüm → Ekran köşeleri:** ekranın dört köşesine siyah, yuvarlak parçalar konur; ekran macOS'taki gibi yuvarlak köşeli görünür.
  Yuvarlaklık 4–40 px arası kaydırıcıyla ayarlanır. Köşeler tıklamaları engellemez ve her pencerenin üstünde kalır.
- **Sistem → Performans:** buzlu cam efektini ve dock animasyonlarını kapatarak işlemci kullanımını azaltabilirsin.
- **Sistem → Dil:** Sistem dili (varsayılan), Türkçe ya da English. İngilizce metinler `lang-en.json` dosyasındadır
  (Türkçe metin → İngilizce); eksik bir metin bulursan oraya eklemen yeterli.
- **Windows açılınca başlat** seçeneği Başlangıç klasörüne bir kısayol koyar.

Tüm ayarlar `settings.json` dosyasında saklanır. Örnek:

```json
{
  "dockMode": "smart",          // fixed | smart | peek
  "dockScale": 1.0,             // dock boyutu: 0.6 – 1.5
  "accent": "#F5B83D",          // vurgu rengi
  "theme": "dark",              // dark | light | auto | system
  "menuBar": true,              // üstte menü çubuğu
  "notch": true,                // ekranın üst ortasında notch
  "pinned": [
    { "name": "Edge", "path": "C:\\...\\msedge.exe" },
    { "name": "Terminal", "path": "...\\wt.exe", "match": ["WindowsTerminal"] }
  ]
}
```

`match`: farklı bir exe adıyla açılan uygulamaları eşlemek için. Hatalar `kovan.log` dosyasına yazılır.

## Kendini toparlama

- `Start-Kovan.vbs` Kovan'ı başlatır ve izler: beklenmedik şekilde kapanırsa (çökme, zorla sonlandırma) 3 saniye sonra
  yeniden açar. *Kovan'dan çık* ve *Yeniden başlat* normal kapanış sayılır. 2 dakika içinde 5'ten fazla çökerse izleme durur.
- Her çökme `kovan.log` dosyasına `COKME:` satırıyla yazılır.
- Kovan beklenmedik şekilde kapanır ve görev çubuğu gizli kalırsa: Kovan'ı yeniden aç ve *Kovan'dan çık* de, ya da
  Görev Yöneticisi'nden *Windows Gezgini*'ni yeniden başlat.
- Bilgisayar uykudan uyanınca menü çubuğu, dock ve notch'un yeri, buzlu cam ve renkler yenilenir.

## Güvenlik

- **Raf şifreli saklanır** (`shelf.dat`, Windows DPAPI): başka bir kullanıcı ya da bilgisayarda açılamaz.
  Raftaki metinler asla çalıştırılmaz, yalnızca panoya kopyalanır.
- Raftan **program/betik** (`.exe`, `.ps1`, `.bat`, `.vbs`, `.msi`, `.lnk`…) ya da **ağ konumundaki** bir dosya açılmadan önce onay istenir.
- **Ağ yollarına** (`\\sunucu\...`) Kovan kendiliğinden erişmez (simge okumaz, varlığını kontrol etmez); böylece Windows'un
  o sunucuya oturum bilgisiyle bağlanması tetiklenmez.
- Wi-Fi: ağ adı ve şifre profile güvenli şekilde yazılır, şifre günlüğe yazılmaz. Şifresiz ağlar otomatik bağlanmaz.
- Günlük (`kovan.log`) 512 KB'yi geçince eskisi `kovan.old.log` olur.
- Buzlu cam için alınan ekran görüntüleri yalnızca bellekte tutulur, diske yazılmaz.

## Geliştirme

Kodun yapısı, test ve ölçüm seçenekleri (`--shot`, `--tick-bench` vb.) için [GELISTIRME.md](GELISTIRME.md).
Derleyici yalnızca C# 5 sözdizimini destekler (`$"..."`, `?.`, `=>` gövdeli üyeler yok).

## Nectar'dan farkları

Wi-Fi/Bluetooth kontrol merkezi, çoklu monitör, pencere önizlemeleri ve takvim senkronizasyonu yok.

## Teşekkür / Credits

Fikir ve görünüm [Nectar](https://github.com/kua8/Nectar)'dan esinlenmiştir. Kovan, Nectar'ın kodunu içermez;
C# ve WPF ile baştan yazılmıştır.

## Lisans / License

[MIT](LICENSE)
