/** Every text the user sees. Turkish only (docs/domain.md). */
export const strings = {
  brand: { first: 'ŞİRKET', second: 'KARNESİ' },
  version: 'Şirket Karnesi v0.1',
  menu: {
    label: 'Ana menü',
    open: 'Menüyü aç',
    close: 'Menüyü kapat',
    soon: 'Yakında',
    scorecard: 'Karne',
    quotes: 'Teklif Hattı',
    jobs: 'İşler ve Gelir',
    expenses: 'Giderler',
    targets: 'Hedefler',
    settings: 'Ayarlar',
  },
  status: {
    loading: { subtitle: 'Bağlantı kontrol ediliyor', title: 'Sistem durumu yükleniyor…' },
    ready: {
      subtitle: 'Uygulama çalışıyor',
      title: 'Sistem hazır',
      text: 'Arayüz, API ve veritabanı birbirine bağlı. Karne ekranı sonraki adımda bu alana gelecek.',
    },
    error: {
      subtitle: 'Bağlantı kurulamadı',
      title: 'Servise ulaşılamıyor',
      text: 'Şu an sunucuya bağlanamıyoruz. Birkaç saniye sonra yeniden deneyin.',
      retry: 'Yeniden dene',
    },
  },
} as const;
