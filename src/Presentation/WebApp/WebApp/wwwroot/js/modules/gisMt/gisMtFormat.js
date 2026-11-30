/**
 * Даты раздела «ГИС МТ»: в API время приходит ISO-строкой или unix-секундами, в таблице — строкой.
 */
export function toDate(value) {
    if (value instanceof Date)
        return Number.isNaN(value.getTime()) ? null : value;

    if (typeof value === "number" && Number.isFinite(value))
        return new Date(value < 1e12 ? value * 1000 : value);

    const text = String(value ?? "").trim();
    if (!text)
        return null;

    const date = new Date(text);
    return Number.isNaN(date.getTime()) ? null : date;
}

function pad(value) {
    return String(value).padStart(2, "0");
}

export function dateTime(value) {
    const date = toDate(value);
    if (!date)
        return "";

    return `${pad(date.getDate())}.${pad(date.getMonth() + 1)}.${date.getFullYear()} ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

export function dateOnly(value) {
    const date = toDate(value);
    if (!date)
        return "";

    return `${pad(date.getDate())}.${pad(date.getMonth() + 1)}.${date.getFullYear()}`;
}
