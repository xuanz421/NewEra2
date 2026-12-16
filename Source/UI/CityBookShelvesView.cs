using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NeoModLoader.General;
using NewEra2.Books;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Renders the Local and Scattered pixel-book shelves inside the native CityWindow Books tab,
    /// cloning the native BooksContainer banner and dark book-grid styling and populating real
    /// CultureBookButton (ui/PrefabBook) book sprites backed by World.world.books entities.
    /// </summary>
    public sealed class CityBookShelvesView : MonoBehaviour
    {
        private const string ContentName = "NewEra2CityBookShelves";

        private CityWindow _owner;
        private BooksContainer _nativeTemplate;
        private Transform _nativeBannerTemplate;
        private LayoutElement _size;
        private ShelfVisual _localShelf;
        private ShelfVisual _scatteredShelf;
        private float _refreshAt;
        private long _lastCityId = -1L;
        private int _lastBooksRevision = int.MinValue;
        private int _lastVanillaBookCount = -1;
        private string _lastLanguage = string.Empty;

        internal int ActiveLocalBookIcons => _localShelf?.ActiveCount ?? 0;
        internal int ActiveScatteredBookIcons => _scatteredShelf?.ActiveCount ?? 0;

        private sealed class ShelfVisual
        {
            public RectTransform SectionRoot;
            public GameObject TitleBanner;
            public Text TitleText;
            public Transform BooksGrid;
            public ObjectPoolGenericMono<CultureBookButton> Pool;
            public int ActiveCount;
            public readonly List<Book> Bound = new List<Book>();
            public readonly List<Book> Live = new List<Book>();
            public City City;
            public string Language;
        }

        internal static WindowMetaTab FindBooksTab(ScrollWindow window)
        {
            if (window?.tabs?._tabs == null) return null;
            return window.tabs._tabs.Find(tab => tab != null && tab.tab_elements != null
                && tab.tab_elements.Any(el => el != null && el.GetComponentInChildren<BooksContainer>(true) != null));
        }

        internal static CityBookShelvesView Find(ScrollWindow window)
        {
            return window?.transform_content?.Find(ContentName)?.GetComponent<CityBookShelvesView>();
        }

        internal static void Ensure(CityWindow owner)
        {
            var window = owner?.scroll_window;
            var view = Find(window);
            if (view != null)
            {
                if (view.isActiveAndEnabled) view.Refresh();
                return;
            }

            var tab = FindBooksTab(window);
            if (tab == null) return;

            var nativeContainer = tab.tab_elements
                .Where(el => el != null)
                .Select(el => el.GetComponentInChildren<BooksContainer>(true))
                .FirstOrDefault(c => c != null);
            if (nativeContainer == null || nativeContainer._books_grid == null) return;

            var root = Ne2WindowFactory.CreateRect(ContentName, window.transform_content);
            var layout = root.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(0, 0, 4, 4);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            root.gameObject.SetActive(false);
            var lastEl = tab.tab_elements.LastOrDefault(el => el != null);
            if (lastEl != null) root.SetSiblingIndex(lastEl.GetSiblingIndex() + 1);

            view = root.gameObject.AddComponent<CityBookShelvesView>();
            view._owner = owner;
            view._nativeTemplate = nativeContainer;
            view._nativeBannerTemplate = ResolveBannerTemplate(window.transform_content, tab, nativeContainer);
            view.Build(root);

            window.tabs.addTabContent(tab, root);
            window.tabs.refillTabsWithContent();
            if (window.tabs.isActiveTab(tab)) root.gameObject.SetActive(true);
        }

        private void Build(RectTransform root)
        {
            _size = root.gameObject.AddComponent<LayoutElement>();
            SyncWidth(root);

            var bookPrefab = Resources.Load<CultureBookButton>("ui/PrefabBook");
            _localShelf = CreateShelf("LocalShelfSection", root, bookPrefab);
            _scatteredShelf = CreateShelf("ScatteredShelfSection", root, bookPrefab);
        }

        private ShelfVisual CreateShelf(string name, Transform parent, CultureBookButton bookPrefab)
        {
            var section = Ne2WindowFactory.CreateRect(name, parent);
            var v = section.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 3f;
            v.childAlignment = TextAnchor.UpperCenter;
            v.childControlWidth = true;
            v.childForceExpandWidth = true;
            v.childControlHeight = true;
            v.childForceExpandHeight = false;

            GameObject titleGo;
            Text titleText;
            if (_nativeBannerTemplate != null)
            {
                var srcRect = (RectTransform)_nativeBannerTemplate;
                var srcLe = _nativeBannerTemplate.GetComponent<LayoutElement>();
                float bannerHeight = srcLe != null && srcLe.preferredHeight > 4f ? srcLe.preferredHeight
                    : srcLe != null && srcLe.minHeight > 4f ? srcLe.minHeight
                    : srcRect.rect.height > 4f ? srcRect.rect.height
                    : srcRect.sizeDelta.y > 4f ? srcRect.sizeDelta.y
                    : 20f;

                var titleClone = Instantiate(_nativeBannerTemplate, section, false);
                titleClone.name = "TitleBanner";
                titleGo = titleClone.gameObject;
                titleGo.SetActive(true);

                var bannerLe = titleGo.GetComponent<LayoutElement>() ?? titleGo.AddComponent<LayoutElement>();
                bannerLe.minHeight = bannerHeight;
                bannerLe.preferredHeight = bannerHeight;

                foreach (var cg in titleGo.GetComponentsInChildren<CanvasGroup>(true))
                {
                    cg.alpha = 1f;
                }

                // Strip LocalizedText so vanilla does not overwrite our localized shelf title back to "books"
                foreach (var loc in titleGo.GetComponentsInChildren<LocalizedText>(true))
                {
                    DestroyImmediate(loc);
                }
                titleText = titleGo.GetComponentInChildren<Text>(true);
            }
            else
            {
                var fallbackRow = Ne2WindowFactory.CreateStatRow(section, "TitleBanner");
                titleGo = fallbackRow.gameObject;
                titleText = fallbackRow.name_text;
                titleText.color = new Color(0.98f, 0.82f, 0.34f, 1f);
                if (fallbackRow.value != null) fallbackRow.value.gameObject.SetActive(false);
            }

            var gridClone = Instantiate(_nativeTemplate._books_grid, section, false);
            gridClone.name = "BooksGrid";
            for (int i = gridClone.childCount - 1; i >= 0; i--)
            {
                DestroyImmediate(gridClone.GetChild(i).gameObject);
            }
            gridClone.gameObject.SetActive(true);

            var pool = new ObjectPoolGenericMono<CultureBookButton>(bookPrefab, gridClone);
            return new ShelfVisual
            {
                SectionRoot = section,
                TitleBanner = titleGo,
                TitleText = titleText,
                BooksGrid = gridClone,
                Pool = pool
            };
        }

        private void SyncWidth(RectTransform root)
        {
            float templateWidth = _nativeTemplate != null
                ? ((RectTransform)_nativeTemplate.transform).rect.width
                : 0f;
            float width = templateWidth > 120f ? templateWidth : 0f;
            if (width <= 1f && _owner?.scroll_window != null)
            {
                var window = _owner.scroll_window;
                float vpWidth = window.transform_viewport.rect.width;
                if (vpWidth <= 1f) vpWidth = window._bg_rect.rect.width;
                width = vpWidth > 120f ? Mathf.Max(160f, vpWidth - 14f) : 202f;
            }
            if (width <= 1f) width = 202f;

            root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            _size.minWidth = _size.preferredWidth = width;
            _size.flexibleWidth = 0f;
        }

        private void OnEnable() => Refresh();

        private void Update()
        {
            if (Time.unscaledTime < _refreshAt) return;
            _refreshAt = Time.unscaledTime + 0.5f;

            var city = _owner != null ? _owner.meta_object : null;
            bool validCity = city != null && !city.isRekt();
            long cityId = validCity ? city.getID() : -1L;
            int rev = validCity && ModClass.I?.CityBooks != null ? ModClass.I.CityBooks.GetRevision(city) : -1;
            int vanillaCount = validCity ? city.countBooks() : 0;
            string lang = LocalizedTextManager.instance != null ? LocalizedTextManager.instance.language : string.Empty;

            if (cityId == _lastCityId
                && rev == _lastBooksRevision
                && vanillaCount == _lastVanillaBookCount
                && string.Equals(lang, _lastLanguage, System.StringComparison.Ordinal))
            {
                return;
            }

            Refresh();
        }

        internal void Refresh()
        {
            _refreshAt = Time.unscaledTime + 0.5f;
            var rootRect = (RectTransform)transform;
            SyncWidth(rootRect);

            var city = _owner != null ? _owner.meta_object : null;
            bool validCity = city != null && !city.isRekt();
            var booksSys = ModClass.I?.CityBooks;
            _lastCityId = validCity ? city.getID() : -1L;
            _lastBooksRevision = validCity && booksSys != null ? booksSys.GetRevision(city) : -1;
            _lastVanillaBookCount = validCity ? city.countBooks() : 0;
            _lastLanguage = LocalizedTextManager.instance != null ? LocalizedTextManager.instance.language : string.Empty;

            IReadOnlyList<CityBookSnapshot> localBooks = validCity && booksSys != null
                ? booksSys.GetBooks(city, BookSection.Local)
                : System.Array.Empty<CityBookSnapshot>();
            IReadOnlyList<CityBookSnapshot> scatteredBooks = validCity && booksSys != null
                ? booksSys.GetBooks(city, BookSection.Scattered)
                : System.Array.Empty<CityBookSnapshot>();

            BindShelf(_localShelf, city, L("ne2.book.local_shelf_title", "Local Books"), localBooks);
            BindShelf(_scatteredShelf, city, L("ne2.book.scattered_shelf_title", "Spread Books"), scatteredBooks);

            UpdateEmptyIndicator(city, ActiveLocalBookIcons, ActiveScatteredBookIcons);

            // Unity layout groups schedule rebuilds when pooled children or titles change.
        }

        private static void BindShelf(ShelfVisual shelf, City city, string title, IReadOnlyList<CityBookSnapshot> books)
        {
            if (shelf == null) return;
            shelf.Live.Clear();

            if (World.world?.books != null)
            {
                for (int i = 0; i < books.Count; i++)
                {
                    long id = books[i].NativeBookId;
                    if (id < 0) continue;
                    var entity = World.world.books.get(id);
                    if (entity == null || entity.isRekt()) continue;

                    shelf.Live.Add(entity);
                }
            }

            var language = LocalizedTextManager.current_language?.id;
            bool changed = !ReferenceEquals(shelf.City, city) || shelf.Language != language || shelf.Bound.Count != shelf.Live.Count;
            for (int i = 0; !changed && i < shelf.Live.Count; i++)
                changed = !ReferenceEquals(shelf.Live[i], shelf.Bound[i]);
            if (changed)
            {
                shelf.Pool.clear();
                foreach (var entity in shelf.Live)
                {
                    var btn = shelf.Pool.getNext();
                    btn.create();
                    btn.load(entity);
                }
                shelf.Bound.Clear();
                shelf.Bound.AddRange(shelf.Live);
                shelf.City = city;
                shelf.Language = language;
            }
            int rendered = shelf.Live.Count;
            shelf.ActiveCount = rendered;
            bool visible = rendered > 0;
            shelf.SectionRoot.gameObject.SetActive(visible);
            if (visible && shelf.TitleText != null)
            {
                shelf.TitleText.font = LocalizedTextManager.current_font;
                shelf.TitleText.text = $"{title} ({rendered})";
            }
        }

        private void UpdateEmptyIndicator(City city, int localCount, int scatteredCount)
        {
            if (_owner?.scroll_window?.transform_content == null) return;
            bool anyVanilla = city != null && !city.isRekt() && city.countBooks() > 0;
            bool anyCustom = localCount > 0 || scatteredCount > 0;
            bool anyAnyShelf = anyVanilla || anyCustom;

            if (_nativeTemplate != null)
            {
                bool showNative = anyVanilla || !anyCustom;
                if (_nativeTemplate.gameObject.activeSelf != showNative)
                    _nativeTemplate.gameObject.SetActive(showNative);
            }

            var noItems = _owner.scroll_window.transform_content.GetComponentInChildren<BooksNoItems>(true);
            if (noItems == null || noItems._inner == null) return;
            if (noItems._inner.activeSelf == anyAnyShelf) noItems._inner.SetActive(!anyAnyShelf);
        }

        private static Transform ResolveBannerTemplate(Transform contentRoot, WindowMetaTab booksTab, BooksContainer nativeContainer)
        {
            if (nativeContainer != null && nativeContainer._title != null
                && nativeContainer._title.GetComponentsInChildren<Text>(true).Length == 1)
            {
                return nativeContainer._title;
            }

            if (booksTab?.tab_elements == null) return null;

            Text matchedText = null;
            foreach (var el in booksTab.tab_elements)
            {
                if (el == null) continue;
                foreach (var loc in el.GetComponentsInChildren<LocalizedText>(true))
                {
                    if (loc == null || !string.Equals(loc.key, "books", System.StringComparison.OrdinalIgnoreCase)) continue;
                    if (loc.GetComponentInParent<BooksNoItems>() != null) continue;
                    if (loc.GetComponentInParent<KeyValueField>() != null) continue;
                    matchedText = loc.text ?? loc.GetComponent<Text>();
                    if (matchedText != null) break;
                }
                if (matchedText != null) break;
            }

            if (matchedText == null)
            {
                foreach (var el in booksTab.tab_elements)
                {
                    if (el == null) continue;
                    foreach (var txt in el.GetComponentsInChildren<Text>(true))
                    {
                        if (txt == null) continue;
                        if (nativeContainer != null && nativeContainer._books_grid != null && txt.transform.IsChildOf(nativeContainer._books_grid)) continue;
                        if (txt.GetComponentInParent<BooksNoItems>() != null) continue;
                        if (txt.GetComponentInParent<KeyValueField>() != null) continue;
                        if (el.GetComponentsInChildren<Text>(true).Length == 1)
                        {
                            matchedText = txt;
                            break;
                        }
                    }
                    if (matchedText != null) break;
                }
            }

            if (matchedText == null) return null;

            Transform cur = matchedText.transform;
            while (cur.parent != null
                && cur.parent != contentRoot
                && (nativeContainer == null || cur.parent != nativeContainer.transform)
                && cur.parent.GetComponentInChildren<BooksContainer>(true) == null
                && cur.parent.GetComponentInChildren<BooksNoItems>(true) == null
                && cur.parent.GetComponentInChildren<KeyValueField>(true) == null
                && cur.parent.GetComponentsInChildren<Text>(true).Length == 1)
            {
                cur = cur.parent;
            }

            return cur.GetComponentsInChildren<Text>(true).Length == 1 ? cur : null;
        }

        private static string L(string key, string fallback) => Ne2WindowFactory.LocalizeOr(key, fallback);
    }

    [HarmonyPatch]
    internal static class PatchCityBookShelvesWindow
    {
        [HarmonyPatch(typeof(CityWindow), nameof(CityWindow.showTopPartInformation))]
        [HarmonyPostfix]
        private static void OnCityWindowShow(CityWindow __instance) => CityBookShelvesView.Ensure(__instance);

        [HarmonyPatch(typeof(BooksNoItems), nameof(BooksNoItems.OnEnable))]
        [HarmonyPostfix]
        private static void OnBooksNoItemsEnable(BooksNoItems __instance)
        {
            if (__instance?._inner == null || !__instance._inner.activeSelf) return;
            if (!(__instance._books_window is CityWindow cityWin)) return;
            var city = cityWin.meta_object;
            var books = ModClass.I?.CityBooks;
            if (city == null || city.isRekt() || books == null) return;

            if (books.GetBooks(city, BookSection.Local).Count > 0
                || books.GetBooks(city, BookSection.Scattered).Count > 0)
            {
                __instance._inner.SetActive(false);
            }
        }
    }
}
