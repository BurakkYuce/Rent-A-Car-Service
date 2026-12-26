import type { Permission } from './session-types';

/** Bir düğmenin (ya da bağlantının) görünürlük kapısı ve tetiklediği sunucu ucu. */
export interface DugmeIzni {
  /** Düğme yalnız bu izinlerin HEPSİ varsa görünür (`ben.izinler`, rol değil etkin izin). */
  readonly izinler: readonly Permission[];
  /** Tetiklenen uç: `YÖNTEM /sunucu/rota/şablonu` (ASP.NET rota şablonu, `{id:guid}` dahil). */
  readonly uc: string;
}

/**
 * Düğme → izin haritası (F4.6, Blazor `UcIzinKapsamaTests`'in SPA karşılığı). Düğme ancak ucun gerçekten
 * izin vereceği kullanıcıya gösterilmeli: Blazor'da `/kiralar/cancel` ucu OperationsDelete isterken düğmesi
 * OperationsWrite'a bakıyordu — operatör düğmeyi görüp 403 alıyordu (canlı hata, 2026-08-26).
 *
 * KİLİT: `UiDugmeIzinTests` (backend) bu dosyayı okur; her girişin ucunu gerçek uç tablosunda bulur ve
 * düğmenin izin kümesinin ucun kapısıyla (`IzinMetadata` hepsi + `IzinlerdenBiriMetadata`) TÜM izin
 * kombinasyonlarında aynı kararı verdiğini doğrular. Kullanıcı-bazlı istisna (ek izin/yasak) dahil: grup
 * izni eksik bir düğme (ör. OperationsDelete var, OperationsWrite yok) testte kırmızı olur.
 *
 * Kural: izne göre gizlenen HER düğme/bağlantı izinlerini buradan alır (`OturumServisi.izinlerVar`);
 * izin adı bileşende elle yazılmaz. Asıl kapı her zaman sunucuda — bu yalnız görünürlük.
 */
export const DUGME_IZINLERI = {
  /** Kira listesi "Yeni kira" (SPA formu; kayıt `POST /api/ui/v1/kiralar`). */
  kiraYeni: { izinler: ['OperationsWrite'], uc: 'POST /api/ui/v1/kiralar' },
  /** Kira listesi "Örnek sözleşme" (Blazor PDF ucu). */
  kiraOrnekSozlesme: { izinler: ['OperationsWrite'], uc: 'GET /kiralar/ornek-sozlesme/pdf' },
  /** Kira satırı "Sözleşme PDF" (Blazor PDF ucu). */
  kiraPdf: { izinler: ['OperationsWrite'], uc: 'GET /kiralar/{id:guid}/pdf' },
  /** Kira satırı "İptal" — grup (OperationsWrite) + dar izin (OperationsDelete). */
  kiraIptal: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'POST /api/ui/v1/kiralar/{id:guid}/iptal',
  },
  /** List export: one endpoint group serves every list, so non-rental lists use this too (`export-permissions.spec.ts`). */
  kiraDisaAktar: { izinler: ['ViewReports'], uc: 'GET /listeler/export/{liste}' },
  /** Kira listesi süzgeçleri: ofis, kaynak, personel seçimleri. */
  kiraSecimLokasyon: { izinler: ['OperationsWrite'], uc: 'GET /api/ui/v1/secim/lokasyon' },
  kiraSecimKaynak: { izinler: ['OperationsWrite'], uc: 'GET /api/ui/v1/secim/rezervasyon-kaynagi' },
  kiraSecimPersonel: { izinler: ['OperationsWrite'], uc: 'GET /api/ui/v1/secim/personel' },
  /** Invoice row "PDF". */
  faturaPdf: { izinler: ['FinanceWrite'], uc: 'GET /faturalar/{id:guid}/pdf' },
  /** CRM satırı "Sil" — grup (OperationsWrite) + dar izin (OperationsDelete; kabul C-CRMSIL/C-HUKUK). */
  anketSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/anketler/{id:guid}',
  },
  sikayetSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/sikayetler/{id:guid}',
  },
  assistansSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/assistans-talepleri/{id:guid}',
  },
  hukukSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/hukuk-dosyalari/{id:guid}',
  },
  /** Tanım/katalog satırı "Sil" — grup izni + dar silme izni (güvenlik F3; `DeletePermissionFenceTests`). */
  rezSartiSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/rez-sartlari/{id:guid}',
  },
  filoPlanSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/filo-plan/{id:guid}',
  },
  zeyilSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/regulasyon/zeyiller/{id:guid}',
  },
  sabitKurSil: {
    izinler: ['FinanceWrite', 'FinanceReverse'],
    uc: 'DELETE /api/ui/v1/finans/kurlar/sabit/{id:guid}',
  },
  subeHizmetSil: {
    izinler: ['ManageUsers', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/subeler/{id:guid}/hizmetler/{hizmetId:guid}',
  },
  dokumanSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/dokumanlar/{id:guid}',
  },
  /** Fiyat/sigorta katalogları (tarifeler, matris, gruplar, ürünler, kurallar…) aynı kapıyı paylaşır (CatalogCrud). */
  katalogSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/tarifeler/{id:guid}',
  },
  vardiyaSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/vardiyalar/{id:guid}',
  },
  /** Web sitesi ilanı "Sil" (kaydı siler; yayından kaldırma ayrı durum geçişi) — güvenlik takip (b). */
  ilanSil: {
    izinler: ['OperationsWrite', 'OperationsDelete'],
    uc: 'DELETE /api/ui/v1/web-sitesi/ilanlar/{id:guid}',
  },
  /** Tarife aktar "kanalı sil" (bekleyen satırları toplu siler) — güvenlik takip (a). */
  tarifeKanalSil: {
    izinler: ['ManageUsers', 'OperationsDelete'],
    uc: 'POST /api/ui/v1/tarife-aktar/kanal-sil',
  },
  /** HGS geçişleri "Müşteriye yansıt" — defter yazar (Borç Cari / Alacak Gelir). */
  hgsYansit: { izinler: ['FinanceWrite'], uc: 'POST /api/ui/v1/hgs/gecisler/yansit' },
  /** HGS olası mükerrer geçişi "ayrı geçiş olarak onayla" — para yazmaz, satırı yansıtılabilir yapar. */
  hgsOnayla: { izinler: ['FinanceWrite'], uc: 'POST /api/ui/v1/hgs/gecisler/onayla' },
  /** Kira ekranı KABİS kartı işlemleri — okuma OW|FW, işlemler (yeniden dene / gerekli değil / elle) OW. */
  kabisYenidenDene: {
    izinler: ['OperationsWrite'],
    uc: 'POST /api/ui/v1/kiralar/{id:guid}/kabis/{tur}/yeniden-dene',
  },
  kabisGerekliDegil: {
    izinler: ['OperationsWrite'],
    uc: 'POST /api/ui/v1/kiralar/{id:guid}/kabis/{tur}/gerekli-degil',
  },
  kabisElleBildirildi: {
    izinler: ['OperationsWrite'],
    uc: 'POST /api/ui/v1/kiralar/{id:guid}/kabis/{tur}/elle-bildirildi',
  },
} as const satisfies Readonly<Record<string, DugmeIzni>>;

export type ButtonName = keyof typeof DUGME_IZINLERI;
