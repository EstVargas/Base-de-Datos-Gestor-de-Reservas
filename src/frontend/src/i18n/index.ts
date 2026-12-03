import i18n from 'i18next';
import { initReactI18next } from 'react-i18next';
import es from './es.json';
import en from './en.json';

// Español por defecto. Agregar un idioma = agregar un archivo y una línea en `resources` y en LANGUAGES.
export const LANGUAGES = [
  { code: 'es', label: 'Español' },
  { code: 'en', label: 'English' },
] as const;

const KEY = 'gr.language';

function saved(): string {
  try {
    return localStorage.getItem(KEY) ?? 'es';
  } catch {
    return 'es';
  }
}

i18n.use(initReactI18next).init({
  resources: { es: { translation: es }, en: { translation: en } },
  lng: saved(),
  fallbackLng: 'es',
  interpolation: { escapeValue: false },
});

i18n.on('languageChanged', (lng) => {
  document.documentElement.lang = lng;
  try {
    localStorage.setItem(KEY, lng);
  } catch {
    // Sin almacenamiento: el idioma vuelve a español al recargar.
  }
});
document.documentElement.lang = i18n.language;

export default i18n;
