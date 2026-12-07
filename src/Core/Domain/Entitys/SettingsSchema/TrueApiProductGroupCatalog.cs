using Domain.GisMt.Models;

namespace Domain.Entitys.SettingsSchema;

/// <summary>
/// Справочник товарных групп Честного знака: код, имя API, русское название.
/// </summary>
public static class TrueApiProductGroupCatalog
{
    private static readonly Dictionary<string, GisMtConnectedProductGroup> ByName =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["lp"] = Item(TrueApiGroup.Lp, "lp", "Товары легкой промышленности"),
            ["clothes"] = Item(TrueApiGroup.Lp, "lp", "Товары легкой промышленности"),
            ["shoes"] = Item(TrueApiGroup.Shoes, "shoes", "Обувь"),
            ["tobacco"] = Item(TrueApiGroup.Tobaco, "tobacco", "Табачная продукция"),
            ["tobaco"] = Item(TrueApiGroup.Tobaco, "tobacco", "Табачная продукция"),
            ["perfumery"] = Item(TrueApiGroup.Perfumery, "perfumery", "Парфюмерная продукция"),
            ["perfume"] = Item(TrueApiGroup.Perfumery, "perfumery", "Парфюмерная продукция"),
            ["tires"] = Item(TrueApiGroup.Tires, "tires", "Шины"),
            ["electronics"] = Item(TrueApiGroup.Electronics, "electronics", "Фототовары"),
            ["milk"] = Item(TrueApiGroup.Milk, "milk", "Молочная продукция"),
            ["bicycle"] = Item(TrueApiGroup.Bicycle, "bicycle", "Велосипеды"),
            ["wheelchairs"] = Item(TrueApiGroup.Wheelchairs, "wheelchairs", "Кресла-коляски"),
            ["alcohol"] = Item(TrueApiGroup.Alcohol, "alcohol", "Алкоголь"),
            ["otp"] = Item(TrueApiGroup.Otp, "otp", "Альтернативная табачная продукция"),
            ["water"] = Item(TrueApiGroup.Water, "water", "Вода"),
            ["furs"] = Item(TrueApiGroup.Furs, "furs", "Изделия из меха"),
            ["beer"] = Item(TrueApiGroup.Beer, "beer", "Пиво, напитки на основе пива и слабоалкогольные напитки"),
            ["ncp"] = Item(TrueApiGroup.Ncp, "ncp", "Никотиносодержащая продукция"),
            ["bio"] = Item(TrueApiGroup.Bio, "bio", "БАДы"),
            ["antiseptic"] = Item(TrueApiGroup.Antiseptic, "antiseptic", "Антисептики"),
            ["petfood"] = Item(TrueApiGroup.Petfood, "petfood", "Корма для животных"),
            ["seafood"] = Item(TrueApiGroup.Seafood, "seafood", "Икра осетровых и лососевых рыб"),
            ["nabeer"] = Item(TrueApiGroup.Nabeer, "nabeer", "Безалкогольное пиво"),
            ["softdrinks"] = Item(TrueApiGroup.Softdrinks, "softdrinks", "Безалкогольные напитки"),
            ["meat"] = Item(TrueApiGroup.Meat, "meat", "Мясные изделия"),
            ["vetpharma"] = Item(TrueApiGroup.Vetpharma, "vetpharma", "Ветеринарные препараты"),
            ["toys"] = Item(TrueApiGroup.Toys, "toys", "Детские товары"),
            ["radio"] = Item(TrueApiGroup.Radio, "radio", "Радиоэлектронная продукция"),
            ["titan"] = Item(TrueApiGroup.Titan, "titan", "Титановая металлопродукция"),
            ["conserve"] = Item(TrueApiGroup.Conserve, "conserve", "Консервированные продукты"),
            ["vegetableoil"] = Item(TrueApiGroup.Vegetableoil, "vegetableoil", "Растительные масла"),
            ["opticfiber"] = Item(TrueApiGroup.Opticfiber, "opticfiber", "Оптоволокно и оптоволоконная продукция"),
            ["chemistry"] = Item(TrueApiGroup.Chemistry, "chemistry", "Косметика, бытовая химия и товары личной гигиены"),
            ["books"] = Item(TrueApiGroup.Books, "books", "Печатная продукция"),
            ["grocery"] = Item(TrueApiGroup.Grocery, "grocery", "Бакалея"),
            ["pharmaraw"] = Item(TrueApiGroup.Pharmaraw, "pharmaraw", "Лекарственные препараты"),
            ["pharma"] = Item(TrueApiGroup.Pharmaraw, "pharmaraw", "Лекарственные препараты"),
            ["construction"] = Item(TrueApiGroup.Construction, "construction", "Стройматериалы"),
            ["fire"] = Item(TrueApiGroup.Fire, "fire", "Средства обеспечения пожарной безопасности и пожаротушения"),
            ["heater"] = Item(TrueApiGroup.Heater, "heater", "Отопительные приборы"),
            ["cableraw"] = Item(TrueApiGroup.Cableraw, "cableraw", "Кабельно-проводниковая продукция"),
            ["autofluids"] = Item(TrueApiGroup.Autofluids, "autofluids", "Моторные масла"),
            ["polymer"] = Item(TrueApiGroup.Polymer, "polymer", "Полимерные трубы"),
            ["sweets"] = Item(TrueApiGroup.Sweets, "sweets", "Сладости"),
            ["carparts"] = Item(TrueApiGroup.Carparts, "carparts", "Автозапчасти и комплектующие транспортных средств"),
            ["furslp"] = Item(TrueApiGroup.Furslp, "furslp", "Натуральный мех"),
            ["nicotindev"] = Item(TrueApiGroup.Nicotindev, "nicotindev", "Радиоэлектронная продукция. Электронные системы доставки никотина"),
            ["gadgets"] = Item(TrueApiGroup.Gadgets, "gadgets", "Радиоэлектронная продукция. Ноутбуки и смартфоны"),
            ["frozen"] = Item(TrueApiGroup.Frozen, "frozen", "Полуфабрикаты и замороженные продукты"),
            ["fertilizers"] = Item(TrueApiGroup.Fertilizers, "fertilizers", "Удобрения в потребительской упаковке"),
            ["homeware"] = Item(TrueApiGroup.Homeware, "homeware", "Товары для дома и интерьера"),
            ["pyrotechnics"] = Item(TrueApiGroup.Pyrotechnics, "pyrotechnics", "Пиротехнические изделия")
        };

    /// <summary>
    /// Возвращает русское название группы по числовому коду ЧЗ.
    /// </summary>
    public static string TitleByCode(int code)
    {
        foreach (var item in ByName.Values)
        {
            if (item.Code == code)
                return item.GroupName;
        }

        return code.ToString();
    }

    /// <summary>
    /// Возвращает русское название группы по имени API; неизвестное имя возвращается как есть.
    /// </summary>
    public static string TitleByName(string name)
    {
        var value = (name ?? string.Empty).Trim();

        return ByName.TryGetValue(value, out var known) ? known.GroupName : value;
    }

    /// <summary>
    /// Собирает объект группы по коду из ответа Честного знака.
    /// </summary>
    public static GisMtConnectedProductGroup Resolve(string raw)
    {
        var name = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(name))
            return new GisMtConnectedProductGroup();

        if (ByName.TryGetValue(name, out var known))
            return Copy(known);

        return new GisMtConnectedProductGroup
        {
            Name = name,
            GroupName = name
        };
    }

    private static GisMtConnectedProductGroup Item(int code, string name, string groupName)
        => new()
        {
            Code = code,
            Name = name,
            GroupName = groupName
        };

    private static GisMtConnectedProductGroup Copy(GisMtConnectedProductGroup item)
        => new()
        {
            Code = item.Code,
            Name = item.Name,
            GroupName = item.GroupName
        };
}
