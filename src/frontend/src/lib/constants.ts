// Valores que la API acepta. Las zonas horarias son las IANA más comunes para la región; se puede escribir otra.
export const TIME_ZONES = [
  'America/Costa_Rica',
  'America/Panama',
  'America/Guatemala',
  'America/El_Salvador',
  'America/Tegucigalpa',
  'America/Managua',
  'America/Mexico_City',
  'America/Cancun',
  'America/Bogota',
  'America/Lima',
  'America/Guayaquil',
  'America/Santo_Domingo',
  'America/Puerto_Rico',
  'America/New_York',
  'America/Chicago',
  'America/Los_Angeles',
  'Europe/Madrid',
  'UTC',
];

export const CURRENCIES = ['USD', 'CRC', 'EUR', 'MXN', 'COP', 'PEN', 'GTQ', 'PAB', 'DOP'];

export const ROLES = ['SUPER_ADMIN', 'COMPANY_ADMIN', 'OPERATOR', 'RESERVANT_AGENT'] as const;

export const WEEK_DAYS = ['monday', 'tuesday', 'wednesday', 'thursday', 'friday', 'saturday', 'sunday'] as const;
