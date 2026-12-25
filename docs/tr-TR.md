[Orbita](../README.md) · Türkçe · Windows x64 · SE2 4.1.1.97

# Oyuncu kılavuzu

## Kurulum ve başlatma

Windows’ta tek oyunculu oyun içindir. Oyunu ve yükleyiciyi kapatın. Arşivi açın, eklenti klasörünü aşağıdaki dizine kopyalayın ve SE2 Plugin Loader içinde Orbita.dll dosyasını etkinleştirin. Dünyayı yükleyin ve adresi aynı bilgisayardaki tarayıcıda açın.

```text
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\Orbita.dll
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\plugin.json
```

[http://127.0.0.1:18742/](http://127.0.0.1:18742/)

**Ayarlar** → **Harita dili** → **Oyun dili**

## Harita ve keşif

Döndürmek için fareyle sürükleyin, kaydırmak için Shift tuşunu basılı tutarak sürükleyin. Tekerlekle yakınlaştırın. Bir nesneyi seçerek ayrıntılarını görüntüleyebilir, oyuna GPS işareti veya rotaya durak ekleyebilirsiniz. Varış saati tahminidir. Rota gemiyi yönetmez.

**Ayarlar** → **Gezegenlerin yer çekimi bölgeleri**

| Tuş | İşlev |
|---|---|
| `1` | Nesneler |
| `2` | Favoriler |
| `3` | Keşif |
| `4` | Navigasyon |
| `5` | Taktik |
| `J` | Keşif günlüğü |
| `L` | Filo |
| `K` | Depo ve lojistik |
| `B` | Favoriler |
| `/` | Ara |
| `F` | Tüm nesneler göster |
| `Space` | Oyuncu için |
| `,` | Ayarlar |

### Keşif

Çalışan bir cevher dedektörünü asteroide yaklaştırın. Menzildeki hücrelere öncelik vermek için asteroidi seçin. Derinliği ve kalan miktarı ısı haritasıyla karşılaştırın. Boş bir alan henüz keşfedilmemiş olabilir. Kazıdan sonra ölçümler arasında en az beş dakika bekleyin.

## Radar ve telsiz

Anten terminalinden modu ve menzili ayarlayın. Pasif radar enerji tasarrufu sağlar, aktif radar küçük hedefleri algılar. Elektronik harp görünürlüğü azaltır. Uzak bir üs sessizse gücü, yayını ve size ulaşan telsiz bağlantılarını kontrol edin. Kaybolan hedeflerin bilinen son konumu gösterilir.

Silahlar ve ganimet oyuncunun 1 km çevresinde belirlenir. Aktif radar bunları ayrıca antenin çevresinde ayarlanan menzilin yarısına kadar belirler. Bu yarıçap en az 1 km’dir. 10 km menzile ayarlanan aktif radar, antenden 5 km uzaklığa kadar hedefleri tanımlar. Pasif radar tanımlama menzilini artırmaz.

Tahmini konumunu görmek için teması kaybedilen gemiyi seçin. Kesikli çember yalnızca son temasta geminin elektriği varsa ve hızı en az 0,1 m/sn ise görünür. Beş veya daha az bloktan oluşan yapılar temas kaybından sonra kaydedilmez. Yapının yok edildiği doğrulandığında işareti kaldırılır.

- Yalnızca anten · Pasif radar · Aktif radar · Elektronik harp
- Yayını etkinleştir
- **Yönetici** → **Ayarlar** → **Radyo bağlantısı gerektir**

## Filo ve uyarılar

Gemilerinizin bataryalarını, gazlarını, hasarını ve mühimmatını izleyin. Depoda yük arayın ve stokları planla karşılaştırın. Kurallar yalnızca bildirim gönderir. Normal modda haritadaki anten ayarları salt okunurdur.

## Yönetim

Onay tüm sekmeleri etkiler. Düzenlemeden önce dünyayı yedekleyin. Gemiyi silmeden önce numarasını, mesafeyi ve blok sayısını doğrulayın. Tüm yük kaybolur. Toplu temizlik sahibi olan yapıları atlar. İşiniz bitince yönetici modunu kapatın.

**Yönetici** → **Yönetimi** → **Gemiyi sil**

## Sorun giderme ve veriler

Sayfa açılmazsa oyun sürümünü, yükleyiciyi ve günlüğü kontrol edin. Güncellemeden sonra SE2’yi yeniden başlatıp sayfayı yenileyin. Yerel bağlantı noktasını dışarıya açmayın. Yedeklemek için oyunu kapatıp aşağıdaki klasörü kopyalayın. Görüntü ayarları ve favoriler tarayıcıda saklanır. Eklentiyi yükleyiciden devre dışı bırakın.

```text
%APPDATA%\SpaceEngineers2\Orbita\
%APPDATA%\SpaceEngineers2\Orbita\map.log
```

## Kaynak koddan derleme

PowerShell 7 · .NET SDK 9 · [Orbita.csproj](../Orbita.csproj)

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```
