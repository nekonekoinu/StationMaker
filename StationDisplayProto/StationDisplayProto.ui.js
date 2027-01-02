/*!
 * Cities: Skylines II UI Module
 *
 * Id: StationDisplayProto
 * Author: nekonekoinu
 * Version: 0.99.20
 * Dependencies:
 *
 * (The game reads the lines above up to the first one without a colon; "Dependencies:" must be there, even empty.)
 *
 * A button in the top-left row that opens the menu along the bottom of the screen: making stations, laying tracks, setting up lines (RailMenu.cs).
 * The same button stands at the left of the icons in the bar at the bottom.
 * Backed by StationPanelSystem.cs (group "StationDisplayProto"). Sizes are in rem: px would be too small or off the
 * screen in 4K.
 */

const { bindValue, useValue, trigger } = window["cs2/api"];
const { useLocalization } = window["cs2/l10n"];
const ui = window["cs2/ui"] || {};
const React = window.React;
const h = React.createElement;

const GROUP = "StationDisplayProto";
const ICON = "coui://ui-mods/station-display-ui/station.svg";
const TOOLBAR_ICON = "coui://ui-mods/station-display-ui/toolbar.svg";      // the same picture in color
const SHORTEST = 80, LONGEST = 480, STEP = 10;
const PRESETS = [120, 220, 320, 420, 480];

const active$ = bindValue(GROUP, "active", false);
const topIcon$ = bindValue(GROUP, "topIcon", true);
const barIcon$ = bindValue(GROUP, "barIcon", true);
const guide$ = bindValue(GROUP, "guide", false);
const news$ = bindValue(GROUP, "news", false);
const version$ = bindValue(GROUP, "version", "");
const guideAgain$ = bindValue(GROUP, "guideAgain", false);
const longest$ = bindValue(GROUP, "longest", LONGEST);
const cars$ = bindValue(GROUP, "cars", "");
const language$ = bindValue(GROUP, "language", "");
const names$ = bindValue(GROUP, "names", true);
const look$ = bindValue(GROUP, "look", "");
const looks$ = bindValue(GROUP, "looks", "");
const buildings$ = bindValue(GROUP, "buildings", "");
const building$ = bindValue(GROUP, "building", "");
const form$ = bindValue(GROUP, "form", "");
const fields$ = bindValue(GROUP, "fields", "");
const whole$ = bindValue(GROUP, "whole", "");
const troubles$ = bindValue(GROUP, "pluginTroubles", 0);
const report$ = bindValue(GROUP, "pluginReport", "");
const neighbours$ = bindValue(GROUP, "neighbours", true);
const cross$ = bindValue(GROUP, "cross", true);
const outside$ = bindValue(GROUP, "outside", true);
const page$ = bindValue(GROUP, "page", 0);
const aside$ = bindValue(GROUP, "aside", false);
// what a right click does now: true = it takes back what was done last, false = it closes the menu
const takesBack$ = bindValue(GROUP, "takesBack", false);
const tracks$ = bindValue(GROUP, "tracks", "");
const kinds$ = bindValue(GROUP, "kinds", "");
const lines$ = bindValue(GROUP, "lines", "");
const way$ = bindValue(GROUP, "way", -1);
const waysOff$ = bindValue(GROUP, "waysOff", 0);
const metro$ = bindValue(GROUP, "metro", false);
const canAbreast$ = bindValue(GROUP, "canAbreast", false);
const count$ = bindValue(GROUP, "count", 1);
const gap$ = bindValue(GROUP, "gap", 8);
const one$ = bindValue(GROUP, "one", "");
const level$ = bindValue(GROUP, "level", false);
const crossing$ = bindValue(GROUP, "crossing", "");
const chosen$ = bindValue(GROUP, "chosen", 0);
const stage$ = bindValue(GROUP, "stage", 0);
const hallChosen$ = bindValue(GROUP, "hallChosen", false);
const moreHalls$ = bindValue(GROUP, "moreHalls", 0);
const entry$ = bindValue(GROUP, "entry", 0);
const further$ = bindValue(GROUP, "further", 0);
const atEnd$ = bindValue(GROUP, "atEnd", 0);
const plan$ = bindValue(GROUP, "plan", "");
const notes$ = bindValue(GROUP, "notes", "");
const tagAt$ = bindValue(GROUP, "tagAt", "");
const inside$ = bindValue(GROUP, "inside", true);

const hall$ = bindValue(GROUP, "hall", 0);
const posts$ = bindValue(GROUP, "posts", 0);
const postSize$ = bindValue(GROUP, "postSize", 1);
const postShape$ = bindValue(GROUP, "postShape", 0);
const classicSize$ = bindValue(GROUP, "classicSize", 1);
const classicWings$ = bindValue(GROUP, "classicWings", true);
const classicTurn$ = bindValue(GROUP, "classicTurn", 0);
const classicQuarter$ = bindValue(GROUP, "classicQuarter", 0);
const classicRear$ = bindValue(GROUP, "classicRear", 0);
const platformHeight$ = bindValue(GROUP, "platformHeight", 1);
const tower$ = bindValue(GROUP, "tower", 0);
const links$ = bindValue(GROUP, "links", false);
const overRoad$ = bindValue(GROUP, "overRoad", true);
const keys$ = bindValue(GROUP, "keys", "");
const facing$ = bindValue(GROUP, "facing", 0);
const sideDoors$ = bindValue(GROUP, "sideDoors", 0);
const single$ = bindValue(GROUP, "single", false);
const singleSide$ = bindValue(GROUP, "singleSide", 0);
const mall$ = bindValue(GROUP, "mall", 0);
const greatRoof$ = bindValue(GROUP, "greatRoof", false);
const paving$ = bindValue(GROUP, "paving", true);
const doors$ = bindValue(GROUP, "doors", false);
const turning$ = bindValue(GROUP, "turning", true);
const joined$ = bindValue(GROUP, "joined", true);
const escalators$ = bindValue(GROUP, "escalators", true);
const footBridge$ = bindValue(GROUP, "footBridge", true);
const wrap$ = bindValue(GROUP, "wrap", true);
const shops$ = bindValue(GROUP, "shops", false);

const send = (name, ...args) => {
    trigger(GROUP, name, ...args);
    try { trigger("audio", "playSound", "select-item", 1); } catch (e) { /* no sound */ }
};

const useText = () => {
    const { translate } = useLocalization();
    return (key, fallback) => translate("StationDisplayProto.UI." + key, fallback) || fallback;
};

// Its own colours, not the ones of the game's theme: navy, and a quiet green (107, 138, 94 as seen) for what is chosen.
// A little darker and less green than what is wanted: on a screen with Windows' Auto HDR everything comes out brighter and more
// vivid (measured: 104, 156, 218 comes out as 112, 193, 255 there).
const BACK = "rgba(17, 25, 39, 0.97)", DARK = BACK, FIELD = "rgba(255, 255, 255, 0.055)";
const TEXT = "rgba(240, 251, 255, 0.92)", SOFT = "rgba(240, 251, 255, 0.62)";
const ACCENT = "rgba(83, 106, 74, 1)", LIT = ACCENT, INK = "white", HEAD = "rgba(146, 176, 134, 1)";
const WIDTH = 1700, HEIGHT = 316;

const row = (more) => Object.assign({ display: "flex", flexDirection: "row", alignItems: "center" }, more);
const useOver = () => {
    const [over, setOver] = React.useState(false);
    return [over, { onMouseEnter: () => setOver(true), onMouseLeave: () => setOver(false) }];
};

// A small button; lit = chosen.
const Key = ({ label, onClick, lit, off, width, plain, icon, pad }) => {
    const [over, mouse] = useOver();
    return h("div", Object.assign({
        onClick: off ? undefined : onClick,
        style: row({
            boxSizing: "border-box", justifyContent: "center", width: width || "auto", minWidth: "26rem", height: "24rem", marginLeft: "3rem", paddingLeft: pad || "7rem", paddingRight: pad || "7rem",
            borderRadius: "5rem", fontSize: "13rem", flexShrink: 0, color: off ? "rgba(240, 251, 255, 0.3)" : lit ? INK : TEXT,
            backgroundColor: lit ? LIT : over && !off ? "rgba(255, 255, 255, 0.16)" : plain ? "rgba(0, 0, 0, 0)" : "rgba(255, 255, 255, 0.14)",
        }),
    }, mouse), icon ? h("img", { src: icon, style: { width: "16rem", height: "16rem", marginRight: "5rem", flexShrink: 0 } }) : null, label);
};

// What can be beside the station in place of a store: StationStudio.Mall.Squares.
const SQUARES = [25, 1, 21, 22, 23, 24, 2];

// An on/off switch with a knob.
const Toggle = ({ on, off, onClick }) => h("div", {
    onClick: off ? undefined : onClick, style: { position: "relative", boxSizing: "border-box", width: "36rem", height: "19rem", marginLeft: "8rem", borderRadius: "10rem", flexShrink: 0, opacity: off ? 0.35 : 1, backgroundColor: on ? ACCENT : "rgba(255, 255, 255, 0.22)" },
}, h("div", { style: { position: "absolute", top: "2rem", left: on ? "19rem" : "2rem", width: "15rem", height: "15rem", borderRadius: "8rem", backgroundColor: on ? INK : "white" } }));

// A box to tick with its words; both can be clicked.
const Check = ({ on, label, onClick }) => {
    const [over, mouse] = useOver();
    return h("div", Object.assign({ onClick, style: row({ boxSizing: "border-box", height: "24rem", paddingLeft: "5rem", paddingRight: "8rem", borderRadius: "5rem", flexShrink: 0, fontSize: "13rem", color: TEXT, backgroundColor: over ? "rgba(255, 255, 255, 0.10)" : "rgba(0, 0, 0, 0)" }) }, mouse),
        h("div", { style: { position: "relative", boxSizing: "border-box", width: "16rem", height: "16rem", marginRight: "7rem", borderRadius: "3rem", flexShrink: 0, borderWidth: "1rem", borderStyle: "solid", borderColor: on ? ACCENT : "rgba(240, 251, 255, 0.55)", backgroundColor: on ? ACCENT : "rgba(0, 0, 0, 0)" } },
            // the tick: two sides of a small box, turned
            on ? h("div", { style: { position: "absolute", boxSizing: "border-box", left: "4.5rem", top: "1rem", width: "5rem", height: "9rem", borderStyle: "solid", borderColor: INK, borderTopWidth: "0", borderLeftWidth: "0", borderRightWidth: "2rem", borderBottomWidth: "2rem", transform: "rotate(45deg)" } }) : null),
        h("div", null, label));
};

const Pill = ({ children, end }) => h("div", {
    style: row({ boxSizing: "border-box", height: "32rem", paddingLeft: "6rem", paddingRight: "5rem", marginRight: end ? "0" : "8rem", pointerEvents: "auto", borderRadius: "8rem", backgroundColor: DARK, color: TEXT, flexShrink: 0, fontSize: "13rem" }),
}, children);

// One of the boxes side by side along the bottom.
const Card = ({ number, title, side, width, last, children }) => h("div", {
    style: {
        position: "relative", boxSizing: "border-box", width: width + "rem", height: HEIGHT + "rem", flexShrink: 0, marginRight: last ? "0" : "8rem", pointerEvents: "auto", borderRadius: "10rem", backgroundColor: BACK, color: TEXT,
        padding: "10rem", display: "flex", flexDirection: "column",
    },
}, title ? h("div", { style: row({ fontSize: "13rem", marginBottom: "7rem", paddingLeft: "2rem", color: HEAD, flexShrink: 0 }) },
    number ? h("div", { style: row({ justifyContent: "center", width: "18rem", height: "18rem", marginRight: "7rem", borderRadius: "9rem", fontSize: "12rem", fontWeight: "bold", color: INK, backgroundColor: ACCENT, flexShrink: 0 }) }, number) : null, h("div", { style: { flexGrow: 1 } }, title), side || null) : null, children);

// why: it has no effect now, for this reason. wrong: nothing can be built with it as it is now.
const Field = ({ title, note, why, wrong, children, gap, tight }) => h("div", { style: { boxSizing: "border-box", marginBottom: gap || (tight ? "4rem" : "5rem"), paddingTop: tight ? "3rem" : "6rem", paddingBottom: tight ? "3rem" : "6rem", paddingLeft: "9rem", paddingRight: "8rem", borderRadius: "6rem", backgroundColor: FIELD, flexShrink: 0 } },
    // where the title and the buttons do not fit side by side, the buttons go below it
    h("div", { style: row({ minHeight: "24rem", flexWrap: "wrap" }) }, h("div", { style: { flexGrow: 1, flexShrink: 1, fontSize: "14rem", marginRight: "4rem", color: why ? "rgba(240, 251, 255, 0.4)" : TEXT } }, title),
        h("div", { style: row({ flexGrow: 1, flexShrink: 0, justifyContent: "flex-end" }) }, children)),
    why || wrong || note ? h("div", { style: { marginTop: tight ? "0" : "2rem", fontSize: "12rem", color: why ? "rgba(222, 190, 120, 0.9)" : wrong ? "rgba(255, 150, 135, 1)" : SOFT } }, why || wrong || note) : null);

// ------------------------------------------------------------ choosing the track

const Step = ({ label, now, done, side }) => h("div", {
    style: row({ boxSizing: "border-box", height: "25rem", marginBottom: "3rem", paddingLeft: "10rem", paddingRight: "3rem", borderRadius: "6rem", fontSize: "14rem", color: now ? INK : done ? TEXT : SOFT, backgroundColor: now ? LIT : FIELD, flexShrink: 0 }),
}, h("div", { style: { boxSizing: "border-box", width: "9rem", height: "9rem", marginRight: "10rem", borderRadius: "5rem", flexShrink: 0, borderWidth: "2rem", borderStyle: "solid", borderColor: now ? INK : done ? HEAD : "rgba(255, 255, 255, 0.3)", backgroundColor: done ? HEAD : "rgba(0, 0, 0, 0)" } }), h("div", { style: { flexGrow: 1 } }, label), side || null);

// What decides which tracks become the station stands here; everything else waits until that is known.
const Choose = ({ text }) => {
    const stage = useValue(stage$);
    const hallChosen = useValue(hallChosen$);
    const moreHalls = useValue(moreHalls$);
    const further = useValue(further$);
    const atEnd = useValue(atEnd$);     // 1: the hall is at the end of the tracks, 2: over them although they end here
    const longest = useValue(longest$);
    const cars = useValue(cars$);
    const neighbours = useValue(neighbours$);
    const cross = useValue(cross$);
    const whole = useValue(whole$);      // a station of another maker, built as it is: what tracks it needs, one line each; nothing to choose about them
    return h(Card, { number: "2", title: text("Choose", "Tracks"), width: 292, side: stage > 0 && stage < 4 ? h("div", { style: { fontSize: "11rem", color: SOFT, paddingRight: "3rem" } }, text("Again", "Right-click: one step back")) : null },
        h(Step, { label: text("Step1", "Click the start point"), now: stage === 0, done: stage > 0 }),
        h(Step, { label: text("Step2", "Click the end point"), now: stage === 1, done: stage > 1 }),
        whole ? null : h(Step, { label: atEnd === 1 || atEnd === 2 && !hallChosen ? text("StepHead", "Terminus hall location") : text("StepHall", "Hall location and facing (optional)"), now: (stage === 2 || stage === 3) && !hallChosen, done: hallChosen || stage === 4,
            side: atEnd === 1 || atEnd === 2 ? h(Key, { label: atEnd === 1 ? text("HeadEnd", "Beyond the track ends") : text("HeadOver", "Over the tracks"), onClick: () => send("toggleTerminus") }) : null }),
        whole ? null : h(Step, { label: text("StepMore", "2nd entrance (optional)"), now: (stage === 2 || stage === 3) && hallChosen && !moreHalls, done: moreHalls > 0,
            side: h(Key, { label: text("Further" + further, ""), onClick: () => send("stepFurther") }) }),
        h("div", { style: { flexGrow: 1 } }),
        whole ? h("div", { style: { boxSizing: "border-box", paddingTop: "8rem", paddingBottom: "5rem", paddingLeft: "10rem", paddingRight: "8rem", borderRadius: "6rem", backgroundColor: FIELD, flexShrink: 0 } },
            whole.split("\n").map((l, i) => h("div", { key: i, style: { marginBottom: "5rem", fontSize: i ? "12rem" : "13rem", color: i ? SOFT : TEXT } }, l))) : null,
        whole ? null : h(Field, { tight: true, title: text("Neighbours", "Include adjacent tracks") }, h(Toggle, { on: neighbours, onClick: () => send("toggleNeighbours") })),
        whole ? null : h(Field, { tight: true, title: text("Cross", "Include crossing track") }, h(Toggle, { on: cross, onClick: () => send("toggleCross") })),
        whole ? null : h(Field, { tight: true, title: text("Longest", "Max station length"), note: cars, gap: "0" },
            h(Key, { label: "−", off: longest <= SHORTEST, onClick: () => send("setLongest", longest - STEP) }),
            h("div", { style: { width: "56rem", marginLeft: "3rem", fontSize: "15rem", fontWeight: "bold", textAlign: "center", flexShrink: 0 } }, longest + " m"),
            h(Key, { label: "+", off: longest >= LONGEST, onClick: () => send("setLongest", longest + STEP) })),
        whole ? null : h("div", { style: row({ marginTop: "4rem", marginLeft: "-3rem", flexShrink: 0 }) },
            PRESETS.map((v) => h(Key, { key: v, label: "" + v, width: "52rem", lit: v === longest, onClick: () => send("setLongest", v) }))));
};

// ------------------------------------------------------------ buildings and their looks

// A picture to choose, with its name; without a picture, the plain sign of the mod.
// "under": so high is the title, and the picture ends above it; else the title lies on the picture.
const Picture = ({ src, title, lit, dim, width, height, onClick, last, under }) => {
    const [over, mouse] = useOver();
    const [missing, setMissing] = React.useState(null);      // no picture there
    const bare = !src || missing === src;
    return h("div", Object.assign({
        onClick,
        style: {
            position: "relative", boxSizing: "border-box", width: width + "rem", height: height + "rem", marginRight: last ? "0" : "6rem", marginBottom: "6rem", borderRadius: "7rem", overflow: "hidden", flexShrink: 0, opacity: dim ? 0.4 : 1,
            borderWidth: "3rem", borderStyle: "solid", borderColor: lit ? ACCENT : over ? "rgba(255, 255, 255, 0.45)" : "rgba(255, 255, 255, 0.08)", backgroundColor: "rgba(255, 255, 255, 0.07)",
        },
    }, mouse),
        h("div", { style: { position: "absolute", left: "0", top: "0", width: "100%", height: under ? (height - 6 - under) + "rem" : "100%", backgroundImage: "url(" + (bare ? ICON : src) + ")", backgroundSize: bare ? "contain" : "cover", backgroundPosition: "center", backgroundRepeat: "no-repeat" } }),
        bare ? null : h("img", { key: src, src: src, onError: () => setMissing(src), style: { position: "absolute", left: "0", top: "0", width: "1rem", height: "1rem", opacity: 0 } }),
        h("div", { style: { position: "absolute", left: "0", right: "0", bottom: "0", boxSizing: "border-box", height: under ? under + "rem" : "auto", paddingTop: lit || under ? "6rem" : "22rem", paddingBottom: "6rem", paddingLeft: "9rem", paddingRight: "9rem", backgroundColor: lit ? LIT : "rgba(0, 0, 0, 0)", backgroundImage: lit || under ? "none" : "linear-gradient(to top, rgba(8, 12, 20, 0.85), rgba(8, 12, 20, 0))", fontSize: width > 250 ? "16rem" : width < 160 ? "12rem" : "13rem", color: "white", whiteSpace: under ? "nowrap" : "normal", overflow: "hidden", textOverflow: "ellipsis" } }, title));
};

const FORMS = ["ground", "elevated", "road", "slope", "cut", "cross", "head"];

// What a building can be. The one the chosen tracks make of it is lit; the picture shows the one under the mouse.
const Chip = ({ label, can, lit, onOver }) => h("div", {
    onMouseEnter: can ? () => onOver(true) : undefined, onMouseLeave: can ? () => onOver(false) : undefined,
    style: row({ boxSizing: "border-box", height: "21rem", marginRight: "4rem", marginBottom: "4rem", paddingLeft: "7rem", paddingRight: "7rem", borderRadius: "5rem", fontSize: "12rem", flexShrink: 0, color: lit ? INK : can ? TEXT : "rgba(240, 251, 255, 0.28)", backgroundColor: lit ? LIT : can ? "rgba(255, 255, 255, 0.13)" : "rgba(255, 255, 255, 0.04)" }),
}, label);

const Buildings = ({ text, looks, look }) => {
    const chosen = useValue(building$);
    const form = useValue(form$);
    const list = useValue(buildings$);
    const all = React.useMemo(() => (list || "").split("\n").filter((l) => l).map((l) => { const [id, title, forms, views] = l.split("\t"); return { id, title, forms: forms.split(","), views: (views || "").split(" ") }; }), [list]);
    const [seen, setSeen] = React.useState("");
    const now = all.find((b) => b.id === chosen);
    const alone = all.length <= 1;
    const picture = (b) => {
        const f = b === now && b.forms.indexOf(seen) >= 0 ? seen : b.forms.indexOf(form) >= 0 ? form : b.forms[0];
        return (b === now && look ? look : b).views[b.forms.indexOf(f)];
    };
    const tiles = h("div", { style: { display: "flex", flexDirection: "row", flexWrap: "wrap" } }, all.map((b, i) => h(Picture, {
        key: b.id, src: picture(b), title: b.title, lit: b.id === chosen, dim: form && b.forms.indexOf(form) < 0, width: alone ? 312 : all.length > 4 ? 146 : 153, height: alone ? 212 : 95, under: alone ? 35 : 27, last: alone || i % 2 === 1, onClick: () => send("setBuilding", b.id),
    })));
    return h("div", { style: { width: "312rem", marginRight: "14rem", flexShrink: 0, display: "flex", flexDirection: "column" } },
        all.length > 4 ? h(Scroll, { width: 318, height: 202 }, tiles) : h("div", { style: { height: alone ? "218rem" : "202rem", flexShrink: 0 } }, tiles),
        h("div", { style: { display: "flex", flexDirection: "row", flexWrap: "wrap", marginTop: "6rem" } }, now ? FORMS.map((f) => h(Chip, { key: f, label: text("Form_" + f, f), can: now.forms.indexOf(f) >= 0, lit: f === form, onOver: (on) => setSeen(on ? f : "") })) : null));
};

const Looks = ({ text }) => {
    const chosen = useValue(look$);
    const building = useValue(building$);
    const list = useValue(looks$);
    const all = React.useMemo(() => (list || "").split("\n").filter((l) => l).map((l) => { const [id, group, title, src, by, views] = l.split("\t"); return { id, group, title, src, by, views: (views || "").split(" ") }; }), [list]);
    const looks = all.filter((l) => l.group === building);
    const troubles = useValue(troubles$);
    const report = (useValue(report$) || "").split("\n").filter((l) => l).slice(0, 3);
    const told = report.length ? 28 * report.length + 8 : 0;      // so high is the text about mistakes
    const now = all.find((l) => l.id === chosen);
    // at the right end of the heading: whose look it is, or that some cannot be read
    const word = troubles > 0 ? text("PluginsBad", "Plugin errors: ") + troubles : now && now.by ? text("LookBy", "by ") + now.by : null;
    const tiles = h("div", { style: { display: "flex", flexDirection: "row", flexWrap: "wrap" } }, looks.map((l, i) => h(Picture, { key: l.id, src: l.src, title: l.title, lit: l.id === chosen, width: looks.length > 4 ? 146 : 153, height: 121, last: i % 2 === 1, onClick: () => send("setLook", l.id) })));
    return h(Card, { number: "1", title: text("Kind", "Station design and variant"), width: 664, side: word ? h("div", { style: { paddingRight: "4rem", fontSize: "12rem", color: troubles > 0 ? "rgba(255, 196, 110, 1)" : SOFT } }, word) : null },
        h("div", { style: { display: "flex", flexDirection: "row", flexShrink: 0 } },
            h(Buildings, { text, looks, look: now }),
            h("div", { style: { width: "318rem", flexShrink: 0 } },
                told ? h("div", { style: { height: told + "rem", overflow: "hidden" } }, report.map((l, i) => h("div", { key: i, style: { width: "306rem", height: "28rem", overflow: "hidden", fontSize: "11rem", lineHeight: "14rem", color: "rgba(255, 196, 110, 1)" } }, l))) : null,
                looks.length > 4 || told ? h(Scroll, { width: 318, height: HEIGHT - 46 - told }, tiles) : tiles)));
};

const Tab = ({ label, lit, onClick }) => {
    const [over, mouse] = useOver();
    return h("div", Object.assign({
        onClick, style: { boxSizing: "border-box", height: "26rem", paddingLeft: "9rem", paddingRight: "9rem", fontSize: "13rem", color: lit ? "white" : over ? TEXT : SOFT, fontWeight: lit ? "bold" : "normal", borderBottomWidth: "2rem", borderBottomStyle: "solid", borderBottomColor: lit ? ACCENT : "rgba(0, 0, 0, 0)" },
    }, mouse), label);
};

// ------------------------------------------------------------ options

const FORM_TITLES = { ground: "Set_ground", elevated: "Set_elevated", road: "Set_road", slope: "Set_slope", cut: "Set_cut", cross: "Set_cross", head: "Set_head" };

// What can be set for the station between the two points: the tool says which of it matters there, and what has no effect now and why.
const Options = ({ text, signs }) => {
    const form = useValue(form$);
    const fields = useValue(fields$);
    const language = useValue(language$);
    const names = useValue(names$);
    const values = {
        Entry: useValue(entry$), Hall: useValue(hall$), Escalators: useValue(escalators$), Inside: useValue(inside$), Wrap: useValue(wrap$), OverRoad: useValue(overRoad$), Facing: useValue(facing$), SideDoors: useValue(sideDoors$),
        SingleSide: useValue(singleSide$), Outside: useValue(outside$), FootBridge: useValue(footBridge$), Doors: useValue(doors$), Turning: useValue(turning$), Joined: useValue(joined$),
        Tower: useValue(tower$), GreatRoof: useValue(greatRoof$), Links: useValue(links$), Shops: useValue(shops$), Paving: useValue(paving$), Posts: useValue(posts$), PostSize: useValue(postSize$), PostShape: useValue(postShape$),
        ClassicSize: useValue(classicSize$), ClassicWings: useValue(classicWings$), ClassicTurn: useValue(classicTurn$), ClassicQuarter: useValue(classicQuarter$), ClassicRear: useValue(classicRear$), PlatformHeight: useValue(platformHeight$),
    };
    const design = useValue(building$);
    // the lowest platforms are not for the classic station
    const heights = design === "classic" ? [1, 2] : [0, 1, 2];
    values.PlatformHeight = Math.max(heights[0], values.PlatformHeight);
    const mall = useValue(mall$);
    const [wanted, setWanted] = React.useState("Hall");
    const width = 398, inner = width - 20;
    if (signs) return h(Card, { title: text("SignsTitle", "Settings"), width },
        h(Field, { title: text("Names", "Show station name on signs"), note: text("NamesNote", "Applies to all stations. Select a station and give it a name to show it on the signs.") }, h(Toggle, { on: names, onClick: () => send("toggleNames") })),
        h(Field, { title: text("Language", "Language on signs"), note: text("LanguageNote", "Changes the signs of all stations made with this tool.") },
            h(Key, { label: "<", onClick: () => send("stepLanguage", -1) }),
            h("div", { style: { width: "66rem", marginLeft: "3rem", fontSize: "13rem", textAlign: "center", flexShrink: 0 } }, language),
            h(Key, { label: ">", onClick: () => send("stepLanguage", 1) })),
        h(Field, { title: text("Joined", "Make tracks part of the station"), note: text("JoinedNew", "Applies to stations you build from now on. Existing stations don't change.") + " " + text(values.Joined ? "JoinedNoteOn" : "JoinedNoteOff", "") }, h(Toggle, { on: values.Joined, onClick: () => send("toggleJoined") })));

    const shown = {}, notice = {};
    (fields || "").split("\n").filter((l) => l).forEach((l) => { const [key, why, told] = l.split("\t"); shown[key] = why || ""; notice[key] = told || ""; });
    const title = text(FORM_TITLES[form] || "Set", "This station");
    const card = (...inside) => h(Card, { number: "3", title, width }, ...inside);
    const only = (said) => card(h("div", { style: { marginTop: "78rem", paddingLeft: "10rem", paddingRight: "10rem", fontSize: "13rem", color: SOFT, textAlign: "center" } }, said));
    const none = text("SetNone", "Choose a start point on a track, then move the cursor along it toward the end point. Once the station is long enough, its settings appear here.");
    // how large the building is, and whether it goes over the tracks or beside them, can be chosen before there is a station
    const early = (key, name, count) => h(Field, { tight: true, key, title: text(key, key), note: text(key + "Note" + values[key], "") }, Array.from({ length: count }, (_, n) => h(Key, { key: n, label: text(key + n, "" + n), lit: n === values[key], onClick: () => send(name, n) })));
    if (!fields && (design === "classic" || design === "modern")) return card(h(Scroll, { key: "early", width: inner, height: HEIGHT - 50 },
        design === "classic" ? early("ClassicSize", "setClassicSize", 5) : null,
        early("Entry", "setEntry", 3),
        h("div", { style: { marginTop: "12rem", paddingLeft: "10rem", paddingRight: "10rem", fontSize: "13rem", color: SOFT, flexShrink: 0 } }, none)));
    if (!fields) return only(none);
    if ("Nothing" in shown) return only(text("SetNothing", "Stations with this design retain their original shape. There are no settings to adjust."));

    // what is said below a setting is about the choice made there
    const told = (key, value) => ((design === "classic" ? text(key + "NoteClassic", "") : "") || text(key + "Note" + value, text(key + "Note", ""))) + (key === "GreatRoof" && form === "cross" ? text("GreatRoofCross", " At a crossing station, it covers only the upper tracks and platforms.") : "") + (key === "Entry" && form === "slope" ? text("EntrySlope", " On a slope, this applies to the side at ground level.") : "");
    const field = (key, ...inside) => h(Field, { tight: true, key, title: text(key, key), note: told(key, values[key] === true ? "On" : values[key] === false ? "Off" : values[key]), why: shown[key], wrong: notice[key] }, ...inside);
    // without an effect it is shown as off, but what the player chose stays
    const toggle = (key) => () => field(key, h(Toggle, { on: values[key] && !shown[key], off: !!shown[key], onClick: () => send("toggle" + key) }));
    const choice = (key, send_, options) => () => field(key, options.map(([n, label]) => h(Key, { key: n, label, lit: n === values[key] && !shown[key], off: !!shown[key], onClick: () => send(send_, n) })));
    const three = (key) => [0, 1, 2].map((n) => [n, text(key + n, "" + n)]);
    const beside = () => [
        shown.Beside ? h("div", { key: "why", style: { marginBottom: "6rem", fontSize: "12rem", color: "rgba(222, 190, 120, 0.9)" } }, shown.Beside) : null,
        h("div", { key: "q", style: { display: "flex", flexDirection: "row", flexWrap: "wrap", flexShrink: 0 } }, SQUARES.map((n, i) => h(Picture, { key: n, width: 86, height: 66, last: i % 4 === 3, dim: !!shown.Beside, src: "coui://ui-mods/station-display-ui/square-" + n + ".png", title: text("Square" + n, ""), lit: n === mall && !shown.Beside, onClick: shown.Beside ? undefined : () => send("setMall", n === mall ? 0 : n) }))),
        shown.Beside ? null : h("div", { key: "said", style: { minHeight: "32rem", marginBottom: "4rem", paddingLeft: "3rem", fontSize: "12rem", color: SOFT, flexShrink: 0 } }, text("MallNote" + mall, "") + (mall ? text("MallAgain", " Click again to return to \"None\".") : "")),
        h(Field, { tight: true, key: "m", title: text("Mall", "Building instead of plaza (stories)"), }, [3, 6, 10, 15].map((n) => h(Key, { key: n, label: "" + n, lit: n === mall && !shown.Beside, off: !!shown.Beside, onClick: () => send("setMall", n === mall ? 0 : n) }))),
    ];
    const pages = [
        ["Hall", { Wrap: choice("Wrap", "setWrap", [[true, text("WrapOn", "Both levels in one")], [false, text("WrapOff", "Under upper tracks")]]), ClassicSize: choice("ClassicSize", "setClassicSize", [0, 1, 2, 3, 4].map((n) => [n, text("ClassicSize" + n, "" + n)])), ClassicWings: toggle("ClassicWings"), Entry: choice("Entry", "setEntry", three("Entry")), ClassicQuarter: choice("ClassicQuarter", "setClassicQuarter", three("ClassicQuarter")), ClassicTurn: choice("ClassicTurn", "setClassicTurn", [0, 1].map((n) => [n, text("ClassicTurn" + n, "" + n)])), ClassicRear: choice("ClassicRear", "setClassicRear", [0, 1].map((n) => [n, text("ClassicRear" + n, "" + n)])), Hall: choice("Hall", "setHall", [0, 1, 2, 3, 4].map((n) => [n, text("Hall" + n, "" + n)])), Facing: choice("Facing", "setFacing", [0, 1].map((n) => [n, text("Facing" + n, "" + n)])), SideDoors: choice("SideDoors", "setSideDoors", three("SideDoors")), Escalators: toggle("Escalators"), Inside: toggle("Inside"), OverRoad: toggle("OverRoad") }],
        ["Platforms", { PlatformHeight: choice("PlatformHeight", "setPlatformHeight", heights.map((n) => [n, text("PlatformHeight" + n, "" + n)])), SingleSide: choice("SingleSide", "setSingle", three("SingleSide")), Outside: toggle("Outside"), FootBridge: toggle("FootBridge"), Doors: toggle("Doors"), Turning: toggle("Turning"), Joined: toggle("Joined") }],
        ["Posts", { Posts: choice("Posts", "setPosts", [0, 1, 2, 3].map((n) => [n, text("Posts" + n, "" + n)])), PostShape: choice("PostShape", "setPostShape", [0, 1].map((n) => [n, text("PostShape" + n, "" + n)])), PostSize: choice("PostSize", "setPostSize", [0, 1, 2, 3].map((n) => [n, text("PostSize" + n, "" + n)])) }],
        ["Extras", { Paving: toggle("Paving"), Tower: choice("Tower", "setTower", [0, 5, 10, 15, 20].map((n) => [n, n === 0 ? text("Tower0", "None") : "" + n])), GreatRoof: toggle("GreatRoof"), Links: toggle("Links"), Shops: toggle("Shops") }],
        ["Beside", { Beside: beside }],
    ].map(([name, all]) => [name, Object.keys(all).filter((key) => key in shown).map((key) => all[key])]).filter(([name, all]) => all.length);
    const page = pages.find(([name]) => name === wanted) || pages[0];
    return card(
        h("div", { style: row({ marginBottom: "7rem", borderBottomWidth: "1rem", borderBottomStyle: "solid", borderBottomColor: "rgba(255, 255, 255, 0.12)", flexShrink: 0 }) },
            pages.map(([name]) => h(Tab, { key: name, label: text("Page_" + name, name), lit: name === page[0], onClick: () => setWanted(name) }))),
        // what does not fit scrolls instead of running over the edge
        h(Scroll, { key: form + page[0], width: inner, height: HEIGHT - 81 }, page[1].map((make) => make())));
};

// ------------------------------------------------------------ the station a click would make

// Red when it can be pressed, grey as long as something is missing.
const Build = ({ text, small }) => {
    const ready = useValue(stage$) === 2;
    const [over, mouse] = useOver();
    return h("div", Object.assign({
        onClick: ready ? () => send("build") : undefined,
        style: row({
            boxSizing: "border-box", justifyContent: "center", height: small ? "24rem" : "42rem", width: small ? "90rem" : "100%", marginRight: small ? "5rem" : "0", borderRadius: small ? "5rem" : "7rem", flexShrink: 0,
            fontSize: small ? "13rem" : "18rem", fontWeight: "bold", color: ready ? "white" : "rgba(240, 251, 255, 0.32)", backgroundColor: !ready ? "rgba(255, 255, 255, 0.09)" : over ? "rgba(214, 60, 52, 1)" : "rgba(186, 42, 38, 1)",
        }),
    }, mouse), text("Build", "Build"));
};

// How high a text becomes; the game's panels do not make room for one another by themselves.
const broad = (value) => {
    let sum = 0;
    for (const c of value) sum += c.charCodeAt(0) > 0x2000 ? 1 : 0.53;
    return sum;
};
const tall = (value, width, size) => Math.max(1, Math.ceil(broad(value) * size * 1.02 / width)) * Math.ceil(size * 1.4);

const NOTE = { "!": "rgba(255, 150, 135, 1)", "+": "rgba(140, 225, 125, 1)", " ": "rgba(242, 201, 76, 1)" };

const Plan = ({ text }) => {
    const stage = useValue(stage$);
    const plan = (useValue(plan$) || "").split("\n").filter((l) => l).map((l) => l.split("\t"));
    const notes = (useValue(notes$) || "").split("\n").filter((l) => l);
    const waits = notes.length > 0 && notes[0][0] === "?";        // not known yet
    const size = notes.join("").length > 60 ? 11 : 12, WIDE = 292;
    // what is said stays in sight; the list above it gets the rest: closer together when it is long, and it scrolls when even that is not enough
    const says = Math.min(118, notes.slice(0, 3).reduce((sum, n) => sum + tall(n.slice(1), WIDE, size) + 3, 0));
    const room = HEIGHT - 45 - 42 - 11 - says;
    const list = (font, least, wide) => {
        const all = plan.map(([key, value]) => {
            const label = text(key, key), first = Math.ceil(broad(label) * font) + 8;
            return { key, value, label, first, high: Math.max(least, tall(value || "", wide - first, font)) };
        });
        return {
            high: all.reduce((sum, r) => sum + r.high, 0),
            rows: all.map((r) => h("div", { key: r.key, style: { display: "flex", flexDirection: "row", alignItems: "flex-start", height: r.high + "rem", paddingLeft: "4rem", fontSize: font + "rem", flexShrink: 0 } },
                h("div", { style: { width: r.first + "rem", flexShrink: 0, whiteSpace: "nowrap", color: SOFT } }, r.label), h("div", { style: { width: wide - r.first + "rem", flexShrink: 0, color: TEXT, textAlign: "right" } }, r.value))),
        };
    };
    let shown = list(13, 21, WIDE);
    if (shown.high > room) shown = list(12, 17, WIDE);
    const scrolls = shown.high > room;
    if (scrolls) shown = list(12, 17, WIDE - 12);
    return h(Card, {
        number: "4", title: text("Plan", "Overview & build"), width: 322, last: true,
        side: h("div", { style: { paddingRight: "4rem", color: stage === 2 ? TEXT : stage === 3 && !waits ? NOTE["!"] : SOFT } }, waits ? "…" : text("Stage" + stage, "")),
    },
        plan.length ? scrolls ? h(Scroll, { width: WIDE + 10, height: room }, shown.rows) : h("div", { style: { flexShrink: 0 } }, shown.rows)
            : notes.length ? null : h("div", { style: { marginTop: "78rem", paddingLeft: "6rem", paddingRight: "6rem", fontSize: "13rem", color: SOFT, textAlign: "center" } }, text("PlanNone", "Choose the start and end points on a track to see the details here.")),
        h("div", { style: { flexGrow: 1, flexShrink: 1, overflow: "hidden", marginTop: "6rem", marginBottom: "5rem" } }, notes.slice(0, 3).map((n, i) => h("div", { key: i, style: { marginBottom: "3rem", paddingLeft: "4rem", paddingRight: "4rem", fontSize: size + "rem", color: NOTE[n[0]] || TEXT } }, n.slice(1)))),
        h(Build, { text }));
};

// ------------------------------------------------------------ laying tracks, setting up lines

const LEFT = 492, RIGHT = WIDTH - LEFT;       // the game's own settings for its tools appear left of this

const table = (list) => (list || "").split("\n").filter((l) => l).map((l) => l.split("\t"));

// A track or kind of line: the game's picture of it and the name.
const Kind = ({ item, lit, text, width }) => {
    const [over, mouse] = useOver();
    const [id, locked, title, picture] = item;
    const off = locked === "1";
    return h("div", Object.assign({
        onClick: off ? undefined : () => send("choose", Number(id)),
        style: row({
            boxSizing: "border-box", width: width + "rem", height: "82rem", marginRight: "6rem", marginBottom: "6rem", paddingLeft: "8rem", paddingRight: "8rem", borderRadius: "7rem", flexShrink: 0, opacity: off ? 0.45 : 1,
            borderWidth: "3rem", borderStyle: "solid", borderColor: lit ? ACCENT : over && !off ? "rgba(255, 255, 255, 0.45)" : "rgba(255, 255, 255, 0.08)", backgroundColor: lit ? "rgba(83, 106, 74, 0.42)" : FIELD,
        }),
    }, mouse),
        h("img", { src: picture, style: { width: "62rem", height: "62rem", marginRight: "8rem", flexShrink: 0 } }),
        h("div", { style: { width: width - 94 + "rem", flexShrink: 0, fontSize: "13rem", color: lit ? "white" : TEXT } }, title, off ? h("div", { style: { fontSize: "11rem", color: SOFT } }, text("Locked", "Locked")) : null));
};

const Scroll = ({ width, height, children }) => {
    const box = { width: width + "rem", height: height + "rem" };
    return ui.Scrollable ? h(ui.Scrollable, { vertical: true, style: box }, children) : h("div", { style: Object.assign({ overflowY: "auto" }, box) }, children);
};

const Wide = ({ label, onClick, off }) => {
    const [over, mouse] = useOver();
    return h("div", Object.assign({ onClick: off ? undefined : onClick, style: row({ boxSizing: "border-box", justifyContent: "center", height: "36rem", borderRadius: "6rem", fontSize: "14rem", flexShrink: 0, color: off ? "rgba(240, 251, 255, 0.4)" : TEXT, backgroundColor: off ? "rgba(255, 255, 255, 0.05)" : over ? "rgba(255, 255, 255, 0.2)" : "rgba(255, 255, 255, 0.12)" }) }, mouse), label);
};

// From above: s = a single track, d = a double one, p = a platform, g = a little space, w = as wide as a platform but without one.
const WAYS = ["s", "s", "d"];
// The game's rule for stations: never a platform on both sides of the same track, so single ones share theirs in pairs.
const arranged = (i, count, gap, text) => {
    const unit = WAYS[i], name = text("Unit" + i, ""), way = unit === "s" ? text("Unit" + i + "Way", "") : "";
    if (count < 2) return { way: unit, label: name + way };
    const fits = gap >= 9.6 && gap <= 19.3;
    let drawn = unit, platforms = 0;
    for (let n = 1; n < count; n++) {
        const here = fits && (unit === "d" || n % 2 === 1);
        if (here) platforms++;
        drawn += (here ? "p" : gap >= 9.6 ? "w" : "g") + unit;
    }
    const label = !platforms ? (unit === "d" && count === 2 && gap < 9.6 ? text("Unit2Twice", "Double × 2") : text("WayMany", "{0} × {1}")) : count === 2 ? text("WayIsland", "{0} + platform + {0}") : text("WayIslands", "{0} × {1} + platform × {2}");
    return { way: drawn, label: label.split("{0}").join(name).replace("{1}", count).replace("{2}", platforms) + way };
};
const Rail = () => h("div", { style: { position: "relative", width: "13rem", height: "46rem", flexShrink: 0 } },
    [2, 11, 20, 29, 38].map((y) => h("div", { key: y, style: { position: "absolute", left: "0", top: y + "rem", width: "13rem", height: "4rem", backgroundColor: "rgba(160, 128, 96, 0.75)" } })),
    [2, 9].map((x) => h("div", { key: "r" + x, style: { position: "absolute", left: x + "rem", top: "0", width: "2rem", height: "46rem", backgroundColor: "rgba(225, 232, 240, 0.95)" } })));
const Seen = ({ way }) => {
    const parts = [];
    way.split("").forEach((c, i) => {
        if (c === "p") parts.push(h("div", { key: i, style: { width: "16rem", height: "46rem", marginLeft: "3rem", marginRight: "3rem", borderRadius: "2rem", flexShrink: 0, backgroundColor: "rgba(170, 182, 196, 0.9)" } }));
        else if (c === "g" || c === "w") parts.push(h("div", { key: i, style: { width: c === "g" ? "7rem" : "22rem", flexShrink: 0 } }));
        else for (let k = 0; k < (c === "d" ? 2 : 1); k++) parts.push(h("div", { key: i + "-" + k, style: { marginLeft: k ? "3rem" : "0", flexShrink: 0 } }, h(Rail)));
    });
    return h("div", { style: row({ justifyContent: "center", height: "46rem" }) }, parts);
};

const Way = ({ way, label, lit, off, onClick }) => {
    const [over, mouse] = useOver();
    return h("div", Object.assign({
        onClick: off ? undefined : onClick,
        style: {
            boxSizing: "border-box", width: "267rem", height: "86rem", marginRight: "6rem", marginBottom: "6rem", paddingTop: "8rem", borderRadius: "7rem", flexShrink: 0, opacity: off ? 0.45 : 1,
            borderWidth: "3rem", borderStyle: "solid", borderColor: lit ? ACCENT : over && !off ? "rgba(255, 255, 255, 0.45)" : "rgba(255, 255, 255, 0.08)", backgroundColor: lit ? "rgba(83, 106, 74, 0.42)" : FIELD,
        },
    }, mouse), h(Seen, { way }), h("div", { style: { marginTop: "5rem", fontSize: "12rem", textAlign: "center", color: lit ? "white" : TEXT } }, label));
};

// Several tracks laid as one net, from above: every track with the way trains go on it, and between two of them how far apart they are. A click on a track turns its way, one on a distance takes that one up.
const PLATFORM = 96, WIDEST = 193, TRACK = 40;        // tenths of a metre: from here to there a platform goes between two tracks; how wide a track is
// The ways: along red, against blue, both green; near black with a little of the colour, and a pale arrow in it.
const TINT = { a: "rgba(61, 31, 37, 1)", b: "rgba(24, 43, 72, 1)", t: "rgba(27, 54, 40, 1)" }, TINT_OVER = { a: "rgba(90, 50, 57, 1)", b: "rgba(41, 67, 105, 1)", t: "rgba(45, 82, 61, 1)" }, INKS = { a: "rgba(236, 181, 178, 1)", b: "rgba(172, 203, 238, 1)", t: "rgba(177, 216, 172, 1)" };
// Two sides of a small box, turned.
const Arrow = ({ down, size, way }) => {
    const side = size * 0.42, line = size > 12 ? "2.5rem" : "2rem";
    return h("div", { style: { position: "relative", top: (down ? -1 : 1) * side * 0.25 + "rem", boxSizing: "border-box", width: side + "rem", height: side + "rem", marginTop: size * 0.12 + "rem", marginBottom: size * 0.12 + "rem", flexShrink: 0, borderStyle: "solid", borderColor: INKS[way],
        borderTopWidth: down ? "0" : line, borderLeftWidth: down ? "0" : line, borderBottomWidth: down ? line : "0", borderRightWidth: down ? line : "0", transform: "rotate(45deg)" } });
};
// The way trains go on a track: a round mark in the middle of the picture of it.
const Heading = ({ way, middle, high, over, plain }) => {
    const size = plain ? 11 : 17, pill = plain ? 13 : 22, tall = way === "t" ? (plain ? 24 : 42) : plain ? 13 : 26;
    return h("div", { style: { position: "absolute", left: middle - pill / 2 + "rem", top: (high - tall) / 2 + "rem", width: pill + "rem", height: tall + "rem", borderRadius: pill / 2 + "rem", backgroundColor: (over ? TINT_OVER : TINT)[way], display: "flex", flexDirection: "column", alignItems: "center", justifyContent: "center" } },
        way !== "b" ? h(Arrow, { size, way }) : null, way !== "a" ? h(Arrow, { size, way, down: true }) : null);
};
const Bed = ({ way, wide, high, onClick, plain }) => {
    const [over, mouse] = useOver();
    const inner = plain ? 11 : 20, ties = []; for (let y = 4; y < high - 5; y += plain ? 9 : 13) ties.push(y);
    return h("div", Object.assign({ onClick, style: { position: "relative", boxSizing: "border-box", width: wide + "rem", height: high + "rem", flexShrink: 0, backgroundColor: over && onClick ? "rgba(146, 176, 134, 0.35)" : "rgba(120, 112, 104, 0.35)" } }, onClick ? mouse : {}),
        ties.map((y) => h("div", { key: y, style: { position: "absolute", left: (wide - inner - 6) / 2 + "rem", top: y + "rem", width: inner + 6 + "rem", height: plain ? "3rem" : "4rem", backgroundColor: "rgba(160, 128, 96, 0.75)" } })),
        [0, 1].map((x) => h("div", { key: "r" + x, style: { position: "absolute", left: (wide - inner) / 2 + x * (inner - 2) + "rem", top: "0", width: "2rem", height: high + "rem", backgroundColor: "rgba(225, 232, 240, 0.95)" } })),
        way ? h(Heading, { way, middle: wide / 2, high, over: over && onClick, plain }) : null);
};
const Between = ({ gap, metre, high, bare }) => {
    const wide = (gap - TRACK) / 10 * metre;
    return wide <= 0 ? null : h("div", { style: row({ justifyContent: "center", width: wide + "rem", height: high + "rem", flexShrink: 0, backgroundColor: "rgba(120, 112, 104, 0.35)" }) },
        !bare && gap >= PLATFORM && gap <= WIDEST ? h("div", { style: { width: wide - 0.7 * metre + "rem", height: high - 8 + "rem", borderRadius: "2rem", backgroundColor: "rgba(170, 182, 196, 0.75)" } }) : null);
};
const Reach = ({ gap, lit, left, width, onClick }) => {
    const [over, mouse] = useOver();
    return h("div", Object.assign({ onClick, style: row({ position: "absolute", left: left + "rem", top: "0", boxSizing: "border-box", justifyContent: "center", width: width + "rem", height: "24rem", borderRadius: "5rem", fontSize: "13rem", color: lit ? INK : TEXT, backgroundColor: lit ? LIT : over ? "rgba(255, 255, 255, 0.2)" : "rgba(255, 255, 255, 0.1)" }) }, mouse), (gap / 10).toFixed(1));
};
const readOne = (one) => {
    const p = (one || "").split(";"), list = (s) => (s ? s.split(",").map(Number) : []), kept = Number(p[8] || 0);
    const all = p.slice(10).map((l) => l.split(":")).filter((l) => l.length === 3).map((l) => ({ name: l[0], ways: l[1], gaps: list(l[2]) }));
    return { on: p[0] === "1", can: p[1] === "1", ways: p[2] || "bbaa", gaps: list(p[3] || "40,40,40"), pattern: Number(p[4] || -1), state: p[5] || "0", name: p[6] || "", joint: Number(p[9] || 0), saved: all.slice(0, kept), laid: all.slice(kept) };
};
// The right button on something of the menu. The game may send one event for it or two: once the first has come, the other is left alone.
let rightDown = false;
const onRight = (act, left) => ({
    onMouseDown: (e) => { if (e.button === 2) { rightDown = true; e.stopPropagation(); act(); } else if (e.button === 0 && left) left(e); },
    onContextMenu: (e) => { if (rightDown) return; e.stopPropagation(); act(); },
});
// Those that are there from the start (Settings.Ready), in the order of their names in the texts.
const READY = [["bbaa", [40, 40, 40]], ["bbaa", [40, 100, 40]], ["bbaa", [100, 40, 100]], ["bta", [40, 40]], ["tt", [100]], ["bbbaaa", [40, 40, 40, 40, 40]]];
const nameOf = (ways, gaps) => "StationDisplay Track train " + ways.split("").map((w, i) => (i ? (gaps[i - 1] / 10).toFixed(1) + " " : "") + w).join(" ");
// taken: it is being dragged; box, onTake, onDrop: see Kept.
const Preset = ({ ways, gaps, label, lit, onClick, onRemove, taken, box, onTake, onDrop }) => {
    const [over, mouse] = useOver();
    const metre = Math.min(4.2, 112 / ((gaps.reduce((a, b) => a + b, 0) + TRACK) / 10));
    const ask = onRemove ? onRight(onRemove, onTake) : {};
    if (box) ask.ref = box;
    if (onDrop) ask.onMouseUp = onDrop;
    return h("div", Object.assign({ onClick, style: { boxSizing: "border-box", opacity: taken ? 0.6 : 1, width: "130rem", height: "54rem", marginRight: "6rem", marginBottom: "5rem", paddingTop: "4rem", borderRadius: "7rem", flexShrink: 0, borderWidth: "3rem", borderStyle: "solid", borderColor: taken ? "rgba(255, 255, 255, 0.85)" : lit ? ACCENT : over ? "rgba(255, 255, 255, 0.45)" : "rgba(255, 255, 255, 0.08)", backgroundColor: lit ? "rgba(83, 106, 74, 0.42)" : FIELD } }, onClick || onTake ? mouse : {}, ask),
        h("div", { style: row({ justifyContent: "center", height: "26rem" }) }, ways.split("").map((w, i) => [i ? h(Between, { key: "g" + i, gap: gaps[i - 1], metre, high: 26 }) : null, h(Bed, { key: i, way: w, wide: 4 * metre, high: 26, plain: true })])),
        h("div", { style: { marginTop: "3rem", fontSize: "11rem", lineHeight: "14rem", textAlign: "center", color: lit ? "white" : TEXT } }, label));
};

// Asks before one is taken out of the list.
const Remove = ({ text, gone, onDone }) => h("div", Object.assign(onRight(() => onDone(false)), { style: { position: "absolute", left: "0", top: "0", right: "0", bottom: "0", display: "flex", alignItems: "center", justifyContent: "center", borderRadius: "10rem", backgroundColor: "rgba(6, 10, 17, 0.72)" } }),
    h("div", { style: { boxSizing: "border-box", width: "420rem", padding: "16rem", borderRadius: "10rem", backgroundColor: "rgba(34, 45, 63, 1)", display: "flex", flexDirection: "column", alignItems: "center" } },
        h(Preset, { ways: gone.ways, gaps: gone.gaps, label: gone.label }),
        h("div", { style: { fontSize: "15rem", marginTop: "4rem", textAlign: "center" } }, text("OneRemove", "Remove this layout from the list?")),
        h("div", { style: { fontSize: "12rem", color: SOFT, marginTop: "3rem", marginBottom: "12rem", textAlign: "center" } }, text("OneRemoveNote", "Tracks already laid stay as they are.")),
        h("div", { style: row({}) }, h(Key, { label: text("OneRemoveNo", "Cancel"), width: "130rem", onClick: () => onDone(false) }), h(Key, { label: text("OneRemoveYes", "Remove"), width: "130rem", lit: true, onClick: () => onDone(true) }))));

const One = ({ text, own }) => {
    const [at, setAt] = React.useState(-1);       // which distance is changed; -1 = all
    const [gone, setGone] = React.useState(null);   // the one that is about to be taken out of the list
    const metro = useValue(metro$), level = useValue(level$);
    const { ways, gaps, pattern } = own, count = ways.length, which = at < gaps.length ? at : -1;
    const same = gaps.every((g) => g === gaps[0]), shown = which < 0 ? (same ? gaps[0] : null) : gaps[which], total = gaps.reduce((a, b) => a + b, 0);
    const metre = Math.min(12.5, 400 / ((total + TRACK) / 10)), left = 2 * metre;
    const change = (...w) => send("changeOne", w.join(" "));
    const called = (l) => { const i = READY.findIndex(([w, g]) => nameOf(w, g) === l.name); return Object.assign({ label: i >= 0 ? text("OneSet" + i, "") : l.gaps.map((g) => "" + g / 10).join(" · ") }, l); };
    const kept = own.saved.some((l) => l.name === own.name), whole = own.saved.length >= 30;
    // Dragging one of the saved to another place: while the button is down the others make room for it. A press without moving chooses it.
    const [drag, setDrag] = React.useState(null), [order, setOrder] = React.useState([]);     // order: as the player left them, until the game has it too
    const names = own.saved.map((l) => l.name).join("|");
    React.useEffect(() => { setOrder([]); }, [names]);       // the game has it now, or the list is another one
    const held = React.useRef(null), boxes = React.useRef({});
    let saved = own.saved.map(called);
    if (order.length === saved.length && saved.every((l) => order.indexOf(l.name) >= 0)) saved.sort((a, b) => order.indexOf(a.name) - order.indexOf(b.name));
    if (drag && drag.to >= 0) { const it = saved.find((l) => l.name === drag.name); if (it) { saved = saved.filter((l) => l !== it); saved.splice(drag.to, 0, it); } }
    const take = (name, e) => { held.current = { name, x: e.clientX, y: e.clientY, to: -1 }; setDrag(held.current); };
    const move = (e) => {
        const d = held.current;
        if (!d || d.to < 0 && Math.abs(e.clientX - d.x) + Math.abs(e.clientY - d.y) < 8) return;
        let to = saved.findIndex((l) => { const r = boxes.current[l.name] && boxes.current[l.name].getBoundingClientRect(); return r && e.clientX >= r.left && e.clientX < r.right && e.clientY >= r.top && e.clientY < r.bottom; });
        if (to < 0) to = d.to < 0 ? saved.findIndex((l) => l.name === d.name) : d.to;
        if (to !== d.to) { held.current = Object.assign({}, d, { to }); setDrag(held.current); }
    };
    const drop = () => {
        const d = held.current;
        if (!d) return;
        held.current = null;
        setDrag(null);
        if (d.to < 0) { setAt(-1); change("kind", d.name); return; }
        setOrder(saved.map((l) => l.name));
        change("place", d.to, d.name);
    };
    const laid = own.laid.map(called);
    const step = (label, width, by) => h(Key, { label, width, off: by > 0 ? full : which < 0 ? gaps.every((g) => g <= 40) : shown <= 40, onClick: () => which < 0 ? change("widen", by) : change("gap", which, shown + by) });
    const rooms = gaps.some((g) => g >= PLATFORM && g <= WIDEST), wide = gaps.some((g) => g > WIDEST), full = total >= 600 || (which < 0 ? gaps.every((g) => g >= 200) : shown >= 200);
    const each = Math.min(40, 230 / (gaps.length + 1) - 3) + "rem";       // up to six of them beside the title
    let from = left;
    return [
        h(Card, { key: "a", title: text("OneTitle", "Track layout"), width: RIGHT - 348, side: h("div", { style: row({ marginTop: "-4rem", marginBottom: "-4rem" }) },
            h("div", { style: { fontSize: "12rem", color: SOFT, marginRight: "10rem" } }, level ? text("LevelFirst", "") : text("TrackNote", "Height, curves and snapping are in the panel on the left.")),
            [false, true].map((m) => h(Key, { key: "" + m, label: text(m ? "Rail1" : "Rail0", m ? "Subway" : "Railway"), width: "78rem", lit: m === metro, onClick: () => send("setMetro", m) }))) },
            h("div", { style: row({ alignItems: "flex-start", height: "88rem", flexShrink: 0 }) },
                h("div", { style: { position: "relative", width: (total + TRACK) / 10 * metre + "rem", marginLeft: "4rem", flexShrink: 0 } },
                    h("div", { style: row({}) }, ways.split("").map((w, i) => [i ? h(Between, { key: "g" + i, gap: gaps[i - 1], metre, high: 52 }) : null, h(Bed, { key: i, way: w, wide: 4 * metre, high: 52, onClick: () => change("turn", i) })])),
                    h("div", { style: { position: "relative", height: "24rem", marginTop: "4rem" } }, gaps.map((g, i) => {
                        const x = from, w = g / 10 * metre; from += w;
                        return h(Reach, { key: i, gap: g, lit: which === i, left: x + 1.5, width: w - 3, onClick: () => setAt(which === i ? -1 : i) });
                    }))),
                h("div", { style: { flexGrow: 1 } }),
                h(Across, { text, metres: total / 10, warn: total >= 600 ? text("OneFull", "60 m at most") : total > 400 && (wide || !rooms) ? text("OneHighShort", "elevated: about 40 m") : null }),
                h("div", { style: { width: "280rem", flexShrink: 0 } },
                    h("div", { style: row({ alignItems: "center", justifyContent: "space-between", height: "20rem", paddingLeft: "3rem", paddingRight: "4rem", marginBottom: "3rem" }) },
                        h("div", { style: { fontSize: "13rem", color: HEAD, flexShrink: 0 } }, text("OneWays", "Directions")), h("div", { style: { fontSize: "11rem", color: SOFT } }, text("OneTurn", "You can also click the arrows."))),
                    [[0, 1], [2, 3]].map((r) => h("div", { key: r[0], style: row({ marginBottom: "4rem" }) }, r.map((p) => h(Key, { key: p, label: text("OneWay" + p, ""), width: "134rem", lit: p === pattern, onClick: () => change("ways", p) })))))),
            // both rows of the saved ones are to be seen at once: 144 is the least for that
            h(Scroll, { width: RIGHT - 362, height: 144 },
                h("div", { style: row({ height: "24rem", paddingLeft: "2rem", marginBottom: "2rem" }) }, h("div", { style: { fontSize: "13rem", color: HEAD, marginRight: "14rem" } }, text("OneKept", "Saved layouts")), h("div", { style: { flexGrow: 1, fontSize: "11rem", color: SOFT } }, text("OneRemoveHint", "Drag to reorder, right-click to remove.")),
                    READY.some(([w, g]) => !own.saved.some((l) => l.name === nameOf(w, g))) ? h(Key, { label: text("OneRestore", "Restore built-in layouts"), onClick: () => change("ready") }) : null),
                h("div", { style: { display: "flex", flexDirection: "row", flexWrap: "wrap" } }, saved.map((l) => h(Preset, { key: l.name, ways: l.ways, gaps: l.gaps, label: l.label, lit: l.name === own.name, taken: drag && drag.to >= 0 && drag.name === l.name, box: (el) => { boxes.current[l.name] = el; }, onRemove: () => setGone(Object.assign({ how: "remove" }, l)), onTake: (e) => take(l.name, e), onDrop: drop }))),
                laid.length ? h("div", { style: { fontSize: "13rem", color: HEAD, paddingLeft: "2rem", marginTop: "2rem", marginBottom: "5rem" } }, text("OneLaid", "Previously laid")) : null,
                laid.length ? h("div", { style: { display: "flex", flexDirection: "row", flexWrap: "wrap" } }, laid.map((l) => h(Preset, { key: l.name, ways: l.ways, gaps: l.gaps, label: l.label, lit: l.name === own.name, onRemove: () => setGone(Object.assign({ how: "forget" }, l)), onClick: () => { setAt(-1); change("kind", l.name); } }))) : null),
            h("div", { style: row({ height: "34rem", marginTop: "6rem", flexShrink: 0 }) },
                h(Half, { title: text("Level", "Height"), note: text(level ? "LevelNote" : "LevelHint", ""), last: false },
                    [false, true].map((l) => h(Key, { key: "" + l, label: text(l ? "Level1" : "Level0", ""), width: "104rem", pad: "1rem", lit: l === level, onClick: () => send("setLevel", l) }))),
                h(Half, { title: text("Joint", "Transition length"), note: text("JointNote", "The part where tracks with different layouts meet. The longer it is, the gentler the bend."), last: true },
                    [0, 1, 2, 3].map((n) => h(Key, { key: n, label: text("Joint" + n, ""), width: n ? "66rem" : "96rem", lit: n === own.joint, onClick: () => change("joint", n) })))),
            // over everything while the button is down, so that it is let go here wherever that is
            drag ? h("div", Object.assign(onRight(() => {}), { onMouseMove: move, onMouseUp: drop, style: { position: "absolute", left: "-2000rem", top: "-2400rem", width: "6000rem", height: "3600rem", pointerEvents: "auto" } })) : null,
            gone ? h(Remove, { text, gone, onDone: (yes) => { if (yes) change(gone.how, gone.name); setGone(null); } }) : null),
        h(Card, { key: "b", title: text("Abreast", "Arrangement"), width: 340, last: true, side: own.state === "1" ? h("div", { style: { fontSize: "12rem", color: SOFT } }, text("OneWait", "Getting the track ready…")) : null },
            h(HowLaid, { text, own }),
            h(Field, { tight: true, title: text("OneCount", "Number of tracks") }, [2, 3, 4, 5, 6].map((n) => h(Key, { key: n, label: "" + n, width: "32rem", lit: n === count, onClick: () => { setAt(-1); change("count", n); } }))),
            h(Field, { tight: true, title: text("OneGaps", "Spacing") },
                h(Key, { label: text("OneAll", "All"), width: each, pad: "1rem", lit: which < 0, onClick: () => setAt(-1) }),
                gaps.map((g, i) => h(Key, { key: i, label: (g / 10).toFixed(1), width: each, pad: "1rem", lit: which === i, onClick: () => setAt(i) }))),
            h(Field, { tight: true, title: which < 0 ? text("OneGapAll", "All gaps") : text("OneGapOf", "Gap {0} from left").replace("{0}", which + 1) },
                step("−1", "33rem", -10), step("−0.1", "39rem", -1),
                h("div", { style: { width: "54rem", marginLeft: "3rem", fontSize: shown === null ? "13rem" : "15rem", fontWeight: "bold", textAlign: "center", flexShrink: 0 } }, shown === null ? text("OneMixed", "Mixed") : (shown / 10).toFixed(1) + " m"),
                step("+0.1", "39rem", 1), step("+1", "33rem", 10)),
            // tenths of a metre; 96 and 99 are the least for a platform in between, on the ground and high up
            h("div", { style: row({ marginLeft: "-3rem", marginBottom: "6rem", flexShrink: 0 }) }, [40, 60, 80, 96, 99, 100, 120].map((v) => h(Key, { key: v, label: (v / 10).toFixed(1), width: "42.5rem", pad: "1rem", lit: shown === v, onClick: () => change("gap", which, v) }))),
            // there is room for one text only
            h("div", { style: { fontSize: "12rem", paddingLeft: "2rem", paddingRight: "2rem", color: wide || rooms && total > 400 ? "rgba(222, 190, 120, 0.9)" : rooms ? TEXT : SOFT } }, wide ? text("GapWide", "Too far apart for one station (up to 19.3 m).") : rooms && total > 400 ? text("OneHigh", "If elevated, keep the total width to about 40 m. Otherwise, the tracks stick far out past the columns.") : rooms ? text(gaps.every((g) => g < PLATFORM || g >= 99) ? "OneRoom" : "OneRoomLow", "") : text("OneNoRoom", "To put an island platform between them, make the gap at least 9.6 m (9.9 m if elevated).")),
            h("div", { style: { flexGrow: 1 } }),
            h(Wide, { label: kept ? text("OneSaved", "This layout is saved") : whole ? text("OneFullList", "You can save up to 30") : text("OneSave", "Save this layout"), off: kept || whole, onClick: () => change("save") })),
    ];
};
// Side by side as nets of their own, or all as one; or no new track but places to change between those that are there.
const HowLaid = ({ text, own, crossing }) => h("div", { style: row({ marginLeft: "-3rem", marginRight: "-3rem", marginBottom: "5rem", flexShrink: 0 }) },
    [false, true].map((o) => h(Key, { key: "" + o, label: text(o ? "HowOne" : "HowApart", o ? "As one track" : "Separately"), width: "103rem", pad: "1rem", lit: !crossing && o === own.on, off: o && !own.can, onClick: () => send("setOne", o) })),
    h(Key, { label: text("HowCross", "Build a crossover"), width: "103rem", pad: "1rem", lit: !!crossing, onClick: () => send("startCrossing") }));

// ------------------------------------------------------------ crossovers: where trains change from one track to another

const readCrossing = (s) => {
    const p = (s || "").split(";"), list = (x) => (x ? x.split(",") : []);
    return { on: !!s, stage: Number(p[0] || 0), shape: Number(p[1] || 3), ways: p[2] || "", gaps: list(p[3]).map(Number), pairs: list(p[4]).map((x) => x.split("-").map(Number)), lit: list(p[5]).map((x) => x === "1"), length: Number(p[6] || 0), least: Number(p[7] || 0), count: Number(p[8] || 0), says: p.slice(9).join(";").split("\n").filter((l) => l) };
};
// A line from one point of a picture to another.
const Stroke = ({ x0, y0, x1, y1, color, wide }) => {
    const long = Math.hypot(x1 - x0, y1 - y0);
    return h("div", { style: { position: "absolute", left: (x0 + x1 - long) / 2 + "rem", top: (y0 + y1 - wide) / 2 + "rem", width: long + "rem", height: wide + "rem", borderRadius: wide / 2 + "rem", backgroundColor: color, transform: "rotate(" + Math.atan2(y1 - y0, x1 - x0) * 180 / Math.PI + "deg)" } });
};
const LINK = "rgba(255, 236, 170, 1)";
// The tracks from above, the start at the bottom.
const CrossPicture = ({ own, text }) => {
    const HIGH = 176, shown = own.ways ? own : { ways: "bbaa", gaps: [40, 40, 40], pairs: [[0, 1], [2, 3]], lit: [true, true], shape: own.shape };
    const total = shown.gaps.reduce((a, b) => a + b, 0) + TRACK, metre = Math.min(13, 330 / (total / 10)), middle = [2 * metre];
    shown.gaps.forEach((g) => middle.push(middle[middle.length - 1] + g / 10 * metre));
    const dim = own.ways ? 1 : 0.55, end = (key, top) => h("div", { style: { position: "absolute", left: "0", top: top + "rem", width: "46rem", fontSize: "12rem", color: SOFT } }, text(key, ""));
    return h("div", { style: { position: "relative", width: "400rem", height: HIGH + 26 + "rem", flexShrink: 0 } }, end("CrossEnd", 2), end("CrossStart", HIGH - 18),
        h("div", { style: { position: "absolute", left: "48rem", top: "0", width: total / 10 * metre + "rem", opacity: dim } },
            h("div", { style: row({}) }, shown.ways.split("").map((w, i) => [i ? h(Between, { key: "g" + i, gap: shown.gaps[i - 1], metre, high: HIGH, bare: true }) : null, h(Bed, { key: i, wide: 4 * metre, high: HIGH })])),
            shown.pairs.map(([a, b], i) => shown.lit[i] ? [
                shown.shape & 1 ? h(Stroke, { key: "r" + i, x0: middle[a], y0: HIGH - 10, x1: middle[b], y1: 10, color: LINK, wide: 4 }) : null,
                shown.shape & 2 ? h(Stroke, { key: "l" + i, x0: middle[b], y0: HIGH - 10, x1: middle[a], y1: 10, color: LINK, wide: 4 }) : null] : null),
            shown.ways.split("").map((w, i) => h(Heading, { key: "w" + i, way: w, middle: middle[i], high: HIGH })),
            shown.ways.split("").map((w, i) => h("div", { key: "n" + i, style: { position: "absolute", left: middle[i] - 15 + "rem", top: HIGH + 5 + "rem", width: "30rem", textAlign: "center", fontSize: "13rem", color: TEXT } }, i + 1))));
};
// The shape on its button: two tracks and the way between them.
const CrossMark = ({ shape }) => h("div", { style: { position: "relative", width: "34rem", height: "40rem", marginBottom: "3rem" } },
    [5, 27].map((x) => h("div", { key: x, style: { position: "absolute", left: x + "rem", top: "0", width: "2rem", height: "40rem", backgroundColor: "rgba(225, 232, 240, 0.8)" } })),
    shape & 1 ? h(Stroke, { x0: 6, y0: 36, x1: 28, y1: 4, color: LINK, wide: 3 }) : null, shape & 2 ? h(Stroke, { x0: 28, y0: 36, x1: 6, y1: 4, color: LINK, wide: 3 }) : null);
const CrossShape = ({ shape, lit, label, onClick }) => {
    const [over, mouse] = useOver();
    return h("div", Object.assign({ onClick, style: { boxSizing: "border-box", width: "103rem", height: "76rem", marginLeft: "3rem", marginRight: "3rem", paddingTop: "6rem", borderRadius: "7rem", flexShrink: 0, display: "flex", flexDirection: "column", alignItems: "center", borderWidth: "3rem", borderStyle: "solid", borderColor: lit ? ACCENT : over ? "rgba(255, 255, 255, 0.45)" : "rgba(255, 255, 255, 0.08)", backgroundColor: lit ? "rgba(83, 106, 74, 0.42)" : FIELD } }, mouse),
        h(CrossMark, { shape }), h("div", { style: { fontSize: "12rem", color: lit ? "white" : TEXT } }, label));
};
const Crossing = ({ text, own, one }) => {
    const change = (...w) => send("changeCrossing", w.join(" ")), there = own.stage === 5, ready = own.stage === 2;
    const [over, mouse] = useOver();
    const step = (n) => h("div", { key: n, style: { display: "flex", flexDirection: "row", alignItems: "flex-start", marginBottom: "9rem" } },
        h("div", { style: row({ justifyContent: "center", width: "20rem", height: "20rem", marginRight: "9rem", borderRadius: "10rem", fontSize: "12rem", fontWeight: "bold", flexShrink: 0, color: n === Math.min(own.stage, 2) && !there ? INK : TEXT, backgroundColor: n === Math.min(own.stage, 2) && !there ? LIT : "rgba(255, 255, 255, 0.14)" }) }, n + 1),
        h("div", { style: { flexGrow: 1, flexShrink: 1, width: "100rem", fontSize: "13rem", lineHeight: "18rem", color: n === Math.min(own.stage, 2) && !there ? "white" : SOFT } }, text("CrossStep" + n, "")));
    return [
        h(Card, { key: "a", title: text("CrossTitle", "Crossover"), width: RIGHT - 348, side: h("div", { style: { fontSize: "12rem", color: SOFT } }, text("CrossNote", "Builds a crossover on existing tracks so trains can switch to an adjacent track.")) },
            h("div", { style: { display: "flex", flexDirection: "row", alignItems: "flex-start", marginTop: "4rem" } },
                h(CrossPicture, { own, text }),
                h("div", { style: { width: RIGHT - 348 - 400 - 46 + "rem", marginLeft: "18rem", flexShrink: 0 } }, [0, 1, 2, 3].map(step))),
            h("div", { style: { flexGrow: 1 } }),
            h("div", { style: row({ boxSizing: "border-box", height: "42rem", paddingLeft: "9rem", paddingRight: "9rem", borderRadius: "6rem", backgroundColor: FIELD, flexShrink: 0 }) },
                h("div", { style: { fontSize: "14rem", marginRight: "12rem", flexShrink: 0 } }, text("CrossPairs", "Tracks to connect")),
                own.pairs.length ? own.pairs.map(([a, b], i) => h(Key, { key: a + "-" + b, label: a + 1 + "－" + (b + 1), width: "64rem", lit: own.lit[i], onClick: () => change("pair", i) }))
                    : h("div", { style: { fontSize: "13rem", color: SOFT } }, own.ways ? text("CrossNoPairs", "No tracks to connect here") : "－"),
                h("div", { style: { flexGrow: 1, flexShrink: 1, fontSize: "12rem", color: SOFT, textAlign: "right" } }, text("CrossPairsNote", "Numbered from the left, looking from the start to the end.")))),
        h(Card, { key: "b", title: text("Abreast", "Arrangement"), width: 340, last: true },
            h(HowLaid, { text, own: one, crossing: true }),
            h("div", { style: row({ justifyContent: "space-between", flexShrink: 0, marginBottom: "6rem", paddingLeft: "2rem", paddingRight: "2rem" }) },
                h("div", { style: { fontSize: "14rem", color: HEAD } }, text("CrossShape", "Shape")), h("div", { style: { fontSize: "13rem", color: own.stage === 3 ? NOTE["!"] : ready || there ? TEXT : SOFT } }, text("CrossStage" + own.stage, ""))),
            h("div", { style: row({ marginLeft: "-3rem", marginRight: "-3rem", marginBottom: "8rem", flexShrink: 0 }) }, [3, 1, 2].map((s) => h(CrossShape, { key: s, shape: s, lit: s === own.shape, label: text("CrossShape" + s, ""), onClick: () => change("shape", s) }))),
            h(Field, { tight: true, title: text("CrossLength", "Length") },
                h("div", { style: { fontSize: "12rem", color: own.stage === 3 && own.length < own.least ? NOTE["!"] : SOFT, marginRight: "12rem" } }, own.least ? text("CrossLeast", "At least {0} m").replace("{0}", own.least) : ""),
                h("div", { style: { minWidth: "56rem", fontSize: "15rem", fontWeight: "bold", textAlign: "right", color: own.length ? TEXT : SOFT } }, own.length ? own.length + " m" : "－")),
            h("div", { style: { flexGrow: 1, flexShrink: 1, overflow: "hidden" } }, own.says.slice(0, 3).map((n, i) => h("div", { key: i, style: { marginBottom: "3rem", paddingLeft: "3rem", paddingRight: "3rem", fontSize: "12rem", lineHeight: "16rem", color: NOTE[n[0]] || TEXT } }, n.slice(1))),
                own.says.length ? null : h("div", { style: { paddingLeft: "3rem", fontSize: "12rem", color: SOFT } }, there ? text("CrossLive", "Changes take effect at once.") : own.count ? text("CrossCount", "Crossovers in this city: {0}").replace("{0}", own.count) : "")),
            there ? h(Wide, { label: text("CrossRemove", "Remove this crossover"), onClick: () => change("remove") })
                : h("div", Object.assign({ onClick: ready ? () => change("build") : undefined, style: row({ boxSizing: "border-box", justifyContent: "center", height: "40rem", borderRadius: "7rem", flexShrink: 0, fontSize: "16rem", fontWeight: "bold", color: ready ? "white" : "rgba(240, 251, 255, 0.32)", backgroundColor: !ready ? "rgba(255, 255, 255, 0.09)" : over ? "rgba(214, 60, 52, 1)" : "rgba(186, 42, 38, 1)" }) }, mouse), text("CrossMake", "Build crossover"))),
    ];
};


const Tracks = ({ text }) => {
    const own = readOne(useValue(one$)), crossing = readCrossing(useValue(crossing$));
    return crossing.on ? h(Crossing, { text, own: crossing, one: own }) : own.on ? h(One, { text, own }) : h(Apart, { text, own });
};

// Two settings side by side in one line; what they do is told at the cursor.
const Half = ({ title, note, last, children }) => {
    const box = h("div", { style: row({ boxSizing: "border-box", height: "34rem", marginRight: last ? "0" : "6rem", paddingLeft: "9rem", paddingRight: "6rem", borderRadius: "6rem", backgroundColor: FIELD, flexGrow: last ? 1 : 0, flexShrink: 0 }) },
        h("div", { style: { fontSize: "14rem", color: TEXT, marginRight: "12rem", flexGrow: 1, flexShrink: 0 } }, title), children);
    return ui.Tooltip && note ? h(ui.Tooltip, { tooltip: note, direction: "up" }, box) : box;
};

// Whether tracks go up and down with the ground.
const Height = ({ text }) => {
    const level = useValue(level$);
    return h("div", { style: row({ boxSizing: "border-box", height: "34rem", marginTop: "6rem", paddingLeft: "9rem", paddingRight: "6rem", borderRadius: "6rem", backgroundColor: FIELD, flexShrink: 0 }) },
        h("div", { style: { fontSize: "14rem", color: TEXT, marginRight: "14rem", flexShrink: 0 } }, text("Level", "Height")),
        h("div", { style: { flexGrow: 1, flexShrink: 1, fontSize: "12rem", color: SOFT, marginRight: "6rem" } }, text(level ? "LevelNote" : "LevelHint", "")),
        [false, true].map((l) => h(Key, { key: "" + l, label: text(l ? "Level1" : "Level0", ""), width: "104rem", pad: "1rem", lit: l === level, onClick: () => send("setLevel", l) })));
};

// The same beside the picture of the tracks.
const Across = ({ text, metres, warn }) => h("div", { style: { boxSizing: "border-box", width: "132rem", height: "80rem", marginRight: "10rem", paddingTop: "7rem", borderRadius: "6rem", backgroundColor: FIELD, flexShrink: 0, display: "flex", flexDirection: "column", alignItems: "center" } },
    h("div", { style: { fontSize: "12rem", color: TEXT } }, text("Overall", "Total width")),
    h("div", { style: { fontSize: "17rem", lineHeight: "23rem", fontWeight: "bold" } }, metres.toFixed(1) + " m"),
    h("div", { style: { width: "122rem", fontSize: "11rem", lineHeight: "14rem", textAlign: "center", color: warn ? "rgba(222, 190, 120, 0.9)" : SOFT } }, (warn || text("OverallLines", "between the outer|track centers")).split("|").map((l, i) => h("div", { key: i }, l.replace(/(\d) m/g, "$1\u00a0m")))));

// How far the outermost tracks are apart (the middle of the one from the middle of the other), as all limits for stations are told.
const Overall = ({ text, metres, color, note }) => h("div", { style: row({ justifyContent: "space-between", height: "26rem", marginBottom: "6rem", paddingLeft: "8rem", paddingRight: "8rem", borderRadius: "5rem", backgroundColor: FIELD, flexShrink: 0 }) },
    h("div", { style: { fontSize: "13rem", color: TEXT, flexShrink: 0 } }, text("Overall", "Total width")),
    h("div", { style: { fontSize: "11rem", color: SOFT } }, note || text("OverallNote", "between the outer track centers")),
    h("div", { style: { fontSize: "15rem", fontWeight: "bold", color: color || TEXT, flexShrink: 0 } }, metres === null ? "－" : metres.toFixed(1) + " m"));

const Apart = ({ text, own }) => {
    const list = table(useValue(tracks$));
    const chosen = useValue(chosen$), lit = useValue(way$), off = useValue(waysOff$), metro = useValue(metro$);
    const can = useValue(canAbreast$), count = useValue(count$), gap = Math.round(useValue(gap$) * 10) / 10;
    const several = can && count > 1;
    const total = lit < 0 ? 0 : (WAYS[lit] === "d" ? 4 * count : 0) + (count - 1) * gap, tooWide = several && (gap > 19.3 || total > 140);
    const note = several && gap <= 19.3 && total > 140 ? text("GapTotal", "The total width of {0} m exceeds the 140 m limit for a single station. Reduce the number of tracks or the track spacing.").replace("{0}", total.toFixed(0)) : !several ? text(lit === 0 || lit === 1 ? "GapSingle" : "GapOne", "") : text(gap < 9.6 ? "GapNarrow" : gap < 9.9 ? "GapViaduct" : gap <= 19.3 ? "GapIsland" : "GapWide", "");
    const doubles = several && lit >= 0 && WAYS[lit] === "d" ? text("Doubles", "Lays {0} double tracks side by side ({1} tracks in total).").replace("{0}", count).replace("{1}", 2 * count) : null;
    const wrap = { display: "flex", flexDirection: "row", flexWrap: "wrap" };
    return [
        h(Card, { key: "a", title: text("Ways", "Track type"), width: RIGHT - 348, side: h("div", { style: row({ marginTop: "-4rem", marginBottom: "-4rem" }) },
            h("div", { style: { fontSize: "12rem", color: SOFT, marginRight: "10rem" } }, text("WaysNote", "The icon changes when you change the number of tracks or the spacing on the right.")),
            [false, true].map((m) => h(Key, { key: "" + m, label: text(m ? "Rail1" : "Rail0", m ? "Subway" : "Railway"), width: "78rem", lit: m === metro, onClick: () => send("setMetro", m) }))) },
            h(Scroll, { width: RIGHT - 362, height: 212 },
                h("div", { style: wrap }, WAYS.map((w, i) => h(Way, Object.assign({ key: i, lit: i === lit, off: !!(off & (1 << i)), onClick: () => send("setWay", i) }, arranged(i, i === lit && several ? count : 1, gap, text))))),
                list.length ? h("div", { style: { fontSize: "13rem", color: HEAD, paddingLeft: "2rem", marginTop: "4rem", marginBottom: "6rem" } }, text("OtherTracks", "Other tracks")) : null,
                h("div", { style: wrap }, list.map((t) => h(Kind, { key: t[0], item: t, lit: Number(t[0]) === chosen, text, width: 267 })))),
            h("div", { style: { height: "20rem", paddingLeft: "2rem", fontSize: "12rem", color: SOFT, flexShrink: 0 } }, text("TrackNote", "Height, curves and snapping are in the panel on the left.")),
            h(Height, { text })),
        h(Card, { key: "b", title: text("Abreast", "Arrangement"), width: 340, last: true },
            h(HowLaid, { text, own }),
            own.state === "2" ? h("div", { style: { fontSize: "12rem", color: "rgba(222, 190, 120, 0.9)", paddingLeft: "2rem", marginBottom: "5rem" } }, text("OneFailed", "Tracks with this layout could not be made. Please let us know via \"Report a problem\".")) : null,
            h(Field, { tight: true, title: text("Count", "Number of tracks"), note: doubles }, [1, 2, 3, 4].map((n) => h(Key, { key: n, label: "" + n, width: "32rem", lit: can && n === count, off: !can, onClick: () => send("setCount", n) }))),
            h(Field, { tight: true, title: text("Gap", "Spacing") },
                h(Key, { label: "−1", width: "33rem", off: !several || gap <= 8, onClick: () => send("setGap", gap - 1) }),
                h(Key, { label: "−0.1", width: "39rem", off: !several || gap <= 8, onClick: () => send("setGap", gap - 0.1) }),
                h("div", { style: { width: "58rem", marginLeft: "3rem", fontSize: "15rem", fontWeight: "bold", textAlign: "center", flexShrink: 0, color: several ? TEXT : SOFT } }, several ? gap.toFixed(1) + " m" : "－"),
                h(Key, { label: "+0.1", width: "39rem", off: !several || gap >= 40, onClick: () => send("setGap", gap + 0.1) }),
                h(Key, { label: "+1", width: "33rem", off: !several || gap >= 40, onClick: () => send("setGap", gap + 1) })),
            h("div", { style: row({ marginLeft: "-3rem", marginBottom: "7rem", flexShrink: 0 }) }, [8, 9.6, 9.9, 10, 12, 14, 16, 19].map((v) => h(Key, { key: v, label: v.toFixed(1), width: "36.5rem", pad: "1rem", lit: several && Math.abs(v - gap) < 0.05, off: !several, onClick: () => send("setGap", v) }))),
            lit < 0 ? null : h(Overall, { text, metres: several || WAYS[lit] === "d" ? total : null, color: several && total > 140 ? NOTE["!"] : null }),
            h("div", { style: { fontSize: "12rem", paddingLeft: "2rem", paddingRight: "2rem", color: tooWide ? NOTE["!"] : several && gap >= 9.6 ? TEXT : SOFT } }, note),
            h("div", { style: { flexGrow: 1 } }),
            h(Wide, { label: text("ToStations", "Build a station"), onClick: () => send("turn", 0) })),
    ];
};

const LineRow = ({ line, text }) => {
    const [over, mouse] = useOver();
    const [id, color, name, stops, km, vehicles] = line;
    const cell = (width, value) => h("div", { style: { width: width + "rem", textAlign: "right", flexShrink: 0, color: SOFT } }, value);
    return h("div", Object.assign({
        onClick: () => send("showLine", Number(id)),
        style: row({ boxSizing: "border-box", height: "32rem", marginBottom: "4rem", paddingLeft: "9rem", paddingRight: "12rem", borderRadius: "6rem", fontSize: "13rem", color: TEXT, backgroundColor: over ? "rgba(255, 255, 255, 0.16)" : FIELD }),
    }, mouse),
        h("div", { style: { width: "16rem", height: "16rem", marginRight: "10rem", borderRadius: "8rem", flexShrink: 0, backgroundColor: "rgba(" + color + ", 1)" } }),
        h("div", { style: { flexGrow: 1, flexShrink: 1, overflow: "hidden", whiteSpace: "nowrap" } }, name),
        cell(90, (Number(stops) === 1 ? text("Stop", "# stop") : text("Stops", "# stops")).replace("#", stops)), cell(90, km + " km"), cell(90, (Number(vehicles) === 1 ? text("Vehicle", "# train") : text("Vehicles", "# trains")).replace("#", vehicles)));
};

const overview = () => {
    try {
        trigger("transportationOverview", "setSelectedPassengerType", "Train");
        trigger("game", "showTransportationOverviewPanel", 0);
    } catch (e) { trigger(GROUP, "log", "the overview did not open: " + e); }
};

const Lines = ({ text }) => {
    const kinds = table(useValue(kinds$)), lines = table(useValue(lines$));
    const chosen = useValue(chosen$);
    return [
        h(Card, { key: "a", title: text("NewLine", "New line"), width: 300 },
            h("div", { style: { display: "flex", flexDirection: "row", flexWrap: "wrap", marginBottom: "6rem", flexShrink: 0 } }, kinds.map((t) => h(Kind, { key: t[0], item: t, lit: Number(t[0]) === chosen, text, width: 280 })))),
        h(Card, { key: "b", title: text("AllLines", "Railway and subway lines in this city"), width: RIGHT - 308, last: true, side: h("div", { style: { fontSize: "12rem", color: SOFT } }, text("LinesNote", "Click a line to open its settings: color, name, number of vehicles and more.")) },
            lines.length ? h(Scroll, { width: RIGHT - 328, height: 222 }, lines.map((l) => h(LineRow, { key: l[0], line: l, text })))
                : h("div", { style: { height: "222rem", paddingTop: "80rem", boxSizing: "border-box", textAlign: "center", fontSize: "13rem", color: SOFT } }, text("NoLines", "There are no railway or subway lines yet.")),
            h("div", { style: { flexGrow: 1 } }),
            h(Wide, { label: text("Overview", "Transportation overview"), onClick: overview })),
    ];
};

// The guide over the menu: opens by itself until it has been closed once, or every time while the box in it is ticked. The steps have the numbers of the boxes under it.
const DIR = "coui://ui-mods/station-display-ui/";
const PAGE_ICONS = ["stations", "tracks", "lines"].map((n) => DIR + "page-" + n + ".svg");
const GUIDE = [
    { tab: "Welcome", key: "Guide1", picture: "guide-curve.png", items: "adebc" },
    { tab: "Kinds", key: "GuideKinds", kinds: ["ground", "elevated", "road", "slope", "cut", "cross", "head"] },
    { tab: "Tracks", key: "GuideTracks", picture: "guide-tracks.png", items: "abced" },
    { tab: "Limits", key: "GuideLimits", picture: "guide-heights.png", items: "abcde" },
    { tab: "Steps", key: "Guide2", picture: "guide-points.png", items: "abcd", steps: true },
    { tab: "Colors", key: "Guide3", picture: "guide-colors.png", items: "abcde", colors: ["rgba(255, 204, 13, 1)", "rgba(38, 242, 77, 1)", "rgba(64, 191, 255, 1)", "rgba(255, 255, 255, 1)", "rgba(255, 64, 51, 1)"] },
    { tab: "Extras", key: "GuideExtras", pictures: ["square-25.png", "square-21.png", "square-22.png", "annex-subway.png"], items: "abcde" },
    { tab: "After", key: "Guide4", picture: "air-modern-ground-modern.png", items: "abcd" },
];
const cover = (picture, more) => Object.assign({ borderRadius: "8rem", flexShrink: 0, backgroundImage: "url(" + DIR + picture + ")", backgroundSize: "cover", backgroundPosition: "50% 50%", backgroundRepeat: "no-repeat" }, more);
const FAINT = "rgba(240, 251, 255, 0.78)";

const GuideItems = ({ page, text }) => {
    const mark = (i) => page.steps ? h("div", { style: row({ justifyContent: "center", width: "24rem", height: "24rem", marginRight: "12rem", borderRadius: "12rem", fontSize: "14rem", fontWeight: "bold", color: INK, backgroundColor: ACCENT, flexShrink: 0 }) }, i + 1)
        : page.colors ? h("div", { style: { width: "24rem", height: "24rem", marginRight: "12rem", borderRadius: "6rem", backgroundColor: page.colors[i], flexShrink: 0 } }) : null;
    const many = page.items.length > 4;
    return h("div", { style: { display: "flex", flexDirection: "row", height: "348rem", flexShrink: 0 } },
        page.picture ? h("div", { style: cover(page.picture, { width: "380rem", height: "348rem", marginRight: "24rem" }) })
            : h("div", { style: { width: "388rem", height: "348rem", marginRight: "16rem", flexShrink: 0, display: "flex", flexDirection: "row", flexWrap: "wrap" } }, page.pictures.map((p) => h("div", { key: p, style: cover(p, { width: "186rem", height: "170rem", marginRight: "8rem", marginBottom: "8rem" }) }))),
        h("div", { style: { width: "520rem", flexShrink: 0, display: "flex", flexDirection: "column" } },
            h("div", { style: { fontSize: "24rem", fontWeight: "bold", marginBottom: many ? "11rem" : "16rem", flexShrink: 0 } }, text(page.key, "")),
            page.items.split("").map((c, i) => h("div", { key: c, style: { display: "flex", flexDirection: "row", alignItems: "flex-start", marginBottom: many ? "9rem" : "15rem", flexShrink: 0 } }, mark(i),
                h("div", { style: { flexGrow: 1, flexShrink: 1, width: "100rem" } },
                    h("div", { style: { fontSize: many ? "15rem" : "16rem", fontWeight: "bold", marginBottom: "2rem" } }, text(page.key + c, "")),
                    h("div", { style: { fontSize: many ? "13rem" : "14rem", lineHeight: many ? "17rem" : "20rem", color: FAINT } }, text(page.key + c + "Text", "")))))));
};

// All kinds of stations side by side, each with its picture.
const GuideKinds = ({ page, text }) => {
    const box = (i) => ({ width: "222rem", height: "152rem", marginRight: i % 4 === 3 ? "0" : "12rem", flexShrink: 0 });
    const cell = (title, note) => [h("div", { key: "t", style: { fontSize: "15rem", fontWeight: "bold", marginBottom: "1rem" } }, title), h("div", { key: "n", style: { fontSize: "12.5rem", lineHeight: "16rem", color: FAINT } }, note)];
    return h("div", { style: { height: "348rem", flexShrink: 0 } },
        h("div", { style: { fontSize: "24rem", fontWeight: "bold", marginBottom: "10rem" } }, text(page.key, "")),
        h("div", { style: { display: "flex", flexDirection: "row", flexWrap: "wrap" } },
            page.kinds.map((k, i) => h("div", { key: k, style: box(i) },
                h("div", { style: cover("air-modern-" + k + "-modern.png", { width: "222rem", height: "78rem", marginBottom: "4rem" }) }), cell(text("Form_" + k, k), text("GuideKinds_" + k, "")))),
            h("div", { key: "note", style: Object.assign(box(7), { boxSizing: "border-box", height: "140rem", padding: "12rem", borderRadius: "8rem", backgroundColor: FIELD }) }, cell(text("GuideKindsNote", "The type is chosen for you"), text("GuideKindsNoteText", "It depends on the track height and the terrain. Some station designs don't support every type.")))));
};

const Guide = ({ text, start, onClose }) => {
    const [n, setN] = React.useState(start || 0);
    const again = useValue(guideAgain$);
    const page = GUIDE[n], last = n === GUIDE.length - 1, right = onRight(onClose);
    return h("div", { onMouseDown: right.onMouseDown, onContextMenu: right.onContextMenu, style: { position: "relative", boxSizing: "border-box", alignSelf: "center", width: "960rem", height: "464rem", marginBottom: "10rem", padding: "18rem", pointerEvents: "auto", borderRadius: "10rem", backgroundColor: BACK, color: TEXT, flexShrink: 0, display: "flex", flexDirection: "column" } },
        h("div", { style: row({ height: "26rem", marginBottom: "12rem", flexShrink: 0 }) },
            h("img", { src: ICON, style: { width: "22rem", height: "22rem", marginRight: "6rem" } }),
            GUIDE.map((p, i) => h(Key, { key: p.tab, plain: true, lit: i === n, label: text("GuideTab" + p.tab, p.tab), onClick: () => setN(i) })),
            h("div", { style: { flexGrow: 1 } }),
            h(Key, { plain: true, label: "×", onClick: onClose })),
        page.kinds ? h(GuideKinds, { key: page.tab, page, text }) : h(GuideItems, { key: page.tab, page, text }),
        h("div", { style: { flexGrow: 1 } }),
        h("div", { style: row({ height: "30rem", flexShrink: 0 }) },
            h("div", { style: { width: "56rem", fontSize: "13rem", color: SOFT } }, (n + 1) + " / " + GUIDE.length),
            h(Check, { on: again, label: text("GuideAgain", "Show this next time"), onClick: () => send("toggleGuide") }),
            h(Key, { plain: true, label: text("NewsKey", "What's new"), onClick: () => send("askNews") }),
            h("div", { style: { flexGrow: 1 } }),
            last ? null : h(Key, { label: text("GuideClose", "Close"), width: "110rem", onClick: onClose }),
            n > 0 ? h(Key, { label: text("GuideBack", "Back"), width: "110rem", onClick: () => setN(n - 1) }) : null,
            h(Key, { label: last ? text("GuideStart", "Start") : text("GuideNext", "Next"), lit: true, width: "150rem", onClick: last ? onClose : () => setN(n + 1) })));
};

// What is new: opens by itself once after an update, in the main menu or in the city, whichever is there first (Settings.cs).
const NEWS = { cards: [["News1", "news-platform.png"], ["News2", "news-walls.png"]], lists: [["NewsFixed", 6], ["NewsMore", 5]] };
const News = () => {
    const text = useText();
    const shown = useValue(news$), version = useValue(version$);
    if (!shown) return null;
    const close = () => send("newsDone"), right = onRight(close), k = Math.min(1, fit() * 1.2, window.innerHeight / (860 * unit()));        // the longest, in English, is some 835 high
    const dot = h("div", { style: { width: "6rem", height: "6rem", marginTop: "7rem", marginRight: "9rem", borderRadius: "3rem", backgroundColor: HEAD, flexShrink: 0 } });
    const half = (i) => ({ width: "450rem", marginRight: i ? "0" : "24rem", flexShrink: 0, display: "flex", flexDirection: "column" });
    return h("div", { style: { position: "absolute", left: "0", top: "0", right: "0", bottom: "0", display: "flex", flexDirection: "column", alignItems: "center", justifyContent: "center", pointerEvents: "none" } },
        h("div", { onMouseDown: right.onMouseDown, onContextMenu: right.onContextMenu, style: { boxSizing: "border-box", width: "972rem", padding: "20rem 24rem 18rem 24rem", pointerEvents: "auto", borderRadius: "10rem", backgroundColor: "rgba(17, 25, 39, 1)", color: TEXT, flexShrink: 0, display: "flex", flexDirection: "column", transform: k < 0.999 ? "scale(" + k + ")" : "none" } },
            h("div", { style: row({ height: "28rem", marginBottom: "14rem", flexShrink: 0 }) },
                h("img", { src: ICON, style: { width: "26rem", height: "26rem", marginRight: "10rem" } }),
                h("div", { style: { fontSize: "22rem", fontWeight: "bold", whiteSpace: "nowrap" } }, text("NewsTitle", "What's new in Station Maker {0}").replace("{0}", version)),
                h("div", { style: { flexGrow: 1 } }),
                h(Key, { plain: true, label: "×", onClick: close })),
            h("div", { style: { display: "flex", flexDirection: "row", marginBottom: "18rem", flexShrink: 0 } }, NEWS.cards.map(([key, picture], i) => h("div", { key, style: half(i) },
                h("div", { style: cover(picture, { width: "450rem", height: "224rem", marginBottom: "10rem" }) }),
                h("div", { style: { fontSize: "18rem", fontWeight: "bold", marginBottom: "4rem" } }, text(key, "")),
                h("div", { style: { fontSize: "14rem", lineHeight: "20rem", color: FAINT } }, text(key + "Text", ""))))),
            h("div", { style: { display: "flex", flexDirection: "row", flexShrink: 0 } }, NEWS.lists.map(([key, many], i) => h("div", { key, style: half(i) },
                h("div", { style: { fontSize: "15rem", fontWeight: "bold", color: HEAD, marginBottom: "7rem" } }, text(key, "")),
                Array.from({ length: many }, (_, n) => h("div", { key: n, style: { display: "flex", flexDirection: "row", alignItems: "flex-start", marginBottom: "6rem", flexShrink: 0 } }, dot,
                    h("div", { style: { flexGrow: 1, flexShrink: 1, width: "100rem", fontSize: "14rem", lineHeight: "20rem" } }, text(key + (n + 1), ""))))))),
            h("div", { style: row({ height: "32rem", marginTop: "12rem", flexShrink: 0 }) },
                h("div", { style: { fontSize: "13rem", color: SOFT } }, text("NewsKept", "")),
                h("div", { style: { flexGrow: 1 } }),
                h(Key, { label: text("GuideClose", "Close"), lit: true, width: "150rem", onClick: close }))));
};

// How many cells of the screen from the upper left corner to each one show a part of the preview (Screened in Paint.cs: 36 rows with 64 cells, 16 letters each).
const CELLS = 64, ROWS = 36;
const summed = (cells) => {
    const sum = new Uint16Array((CELLS + 1) * (ROWS + 1));
    if (cells.length !== ROWS * CELLS / 4) return sum;
    for (let y = 0; y < ROWS; y++) for (let x = 0, line = 0; x < CELLS; x++) {
        const bits = parseInt(cells[y * 16 + (x >> 2)], 16);
        if (bits >> (3 - (x & 3)) & 1) line++;
        sum[(y + 1) * (CELLS + 1) + x + 1] = sum[y * (CELLS + 1) + x + 1] + line;
    }
    return sum;
};

// The place for a box beside the preview, as near as can be to what it is about; all in rem. "before": where it was, from the same point. It stays there as long as
// that is free and not much farther than the best place, so that it does not jump about while the camera moves. Where nothing is free it covers as little as possible.
const besidePreview = (cells, screen, room, box, at, before) => {
    const sum = summed(cells), gap = 9, near = gap - 0.01, cw = screen.w / CELLS, ch = screen.h / ROWS, most = { x: Math.max(room.x0, room.x1 - box.w), y: Math.max(room.y0, room.y1 - box.h) };
    const limit = (v, top) => Math.max(0, Math.min(top, v));
    const covers = (x, y) => {
        const x0 = limit(Math.floor((x - near) / cw), CELLS), x1 = limit(Math.ceil((x + box.w + near) / cw), CELLS), y0 = limit(Math.floor((y - near) / ch), ROWS), y1 = limit(Math.ceil((y + box.h + near) / ch), ROWS), n = CELLS + 1;
        return sum[y1 * n + x1] - sum[y0 * n + x1] - sum[y1 * n + x0] + sum[y0 * n + x0];
    };
    const far = (x, y) => Math.hypot(Math.max(x - at.x, 0, at.x - x - box.w), Math.max(y - at.y, 0, at.y - y - box.h)) + 0.12 * Math.abs(x + box.w / 2 - at.x) + (y > at.y ? 20 : 0);
    let best = null;
    const look = (x, y) => {
        const n = covers(x, y);
        if (best && n > best.n) return;
        const d = n ? -far(x, y) : far(x, y);       // if it has to cover something, then as far from the middle as it can
        if (!best || n < best.n || d < best.d) best = { x, y, n, d };
    };
    // right beside the edges of the cells, on the far side of them as seen from the point; and at the ends of the room
    const places = (low, top, size, cell, count, to) => {
        const r = [low, top, Math.max(low, Math.min(top, to - size / 2))];
        for (let i = 0; i <= count; i++) { const over = i * cell + gap, under = i * cell - gap - size; if (over > to - size / 2 && over > low && over < top) r.push(over); if (under <= to - size / 2 && under > low && under < top) r.push(under); }
        return r;
    };
    const xs = places(room.x0, most.x, box.w, cw, CELLS, at.x);
    for (const y of places(room.y0, most.y, box.h, ch, ROWS, at.y)) for (const x of xs) look(x, y);
    if (before) {
        const x = Math.max(room.x0, Math.min(most.x, at.x + before.x)), y = Math.max(room.y0, Math.min(most.y, at.y + before.y)), n = covers(x, y);
        if (best.n ? n <= best.n * 1.2 + 4 : !n && far(x, y) < best.d * 1.3 + 60) return { x, y };
    }
    return best;
};

let menuBox = null;     // the menu, which the label keeps clear of, too

// How many pixels one rem has: as the menu really came out, for it is WIDTH wide. The game's browser tells the size in the style as it was written ("0.0520833vw"), not in pixels.
let measured = null;
const unit = () => {
    try {
        const w = menuBox ? menuBox.offsetWidth : 0;
        if (w > 200) measured = { rem: w / WIDTH, w: window.innerWidth, h: window.innerHeight };
        if (measured && measured.w === window.innerWidth && measured.h === window.innerHeight) return measured.rem;
    } catch (e) { /* as below */ }
    try {
        const size = getComputedStyle(document.documentElement).fontSize, n = parseFloat(size);
        if (n > 0) return /vw$/.test(size) ? n * window.innerWidth / 100 : /vh$/.test(size) ? n * window.innerHeight / 100 : n;
    } catch (e) { /* as below */ }
    return Math.min(window.innerWidth / 1920, window.innerHeight / 1080) || 1;
};

// Beside the preview of the station that is being planned, with a line to it: what it would be, and why it cannot be built (Tag.cs).
const Tag = () => {
    const text = useText();
    const about = (useValue(tagAt$) || "").split(" "), at = about.slice(0, 3).map(Number), cells = about[3] || "";
    const before = React.useRef(null), put = React.useRef(null), facts = React.useRef("");
    const shows = at.length >= 3;
    // for the log: where it came to lie, so that a label that somebody does not see can be explained
    React.useEffect(() => {
        if (!shows) return undefined;
        const timer = setTimeout(() => {
            let r = null;
            try { r = put.current && put.current.getBoundingClientRect(); } catch (e) { /* not known */ }
            let style = "";
            try { style = getComputedStyle(document.documentElement).fontSize; } catch (e) { /* not known */ }
            send("tagSeen", (r ? [r.left, r.top, r.width, r.height].map((n) => Math.round(n)).join(" ") : "nowhere") + "; " + facts.current + "; by its style one rem is " + style);
        }, 400);
        return () => clearTimeout(timer);
    }, [shows]);
    const plan = {};
    for (const [key, value] of (useValue(plan$) || "").split("\n").map((l) => l.split("\t"))) plan[key] = value;
    const notes = (useValue(notes$) || "").split("\n").filter((l) => l);
    if (!shows) { before.current = null; return null; }
    const wrong = notes.filter((n) => n[0] === "!").slice(0, 2), told = wrong.length ? wrong : notes.filter((n) => n[0] === "?").concat(notes.filter((n) => n[0] === " "), notes.filter((n) => n[0] === "+")).slice(0, 3);
    const name = (key) => text(key, key), FONT = 14, PAD = 12;
    const rows = [["PlanLength", "PlanPlatforms"], ["PlanTrains"]].map((keys) => keys.filter((k) => plan[k])).filter((keys) => keys.length);
    const wide = (s, font) => broad(s) * font;
    const needs = Math.max(plan.PlanKind ? wide(plan.PlanKind, FONT + 1) : 0, ...rows.map((keys) => keys.reduce((sum, k) => sum + wide(name(k), FONT - 1) + wide(plan[k], FONT) + 22, 0)));
    const width = Math.max(needs + 6, told.length ? 380 : 0, 120);
    if (!needs && !told.length) return null;
    const lines = (s, font) => Math.max(1, Math.ceil(broad(s) * font * 1.05 / width));
    const box = {
        w: width + PAD * 2,
        h: 20 + (wrong.length ? 27 : 0) + wrong.reduce((sum, n) => sum + lines(n.slice(1), FONT) * 20 + 4, 0) + (plan.PlanKind ? 24 : 0) + rows.length * 20 + (wrong.length ? 0 : told.reduce((sum, n) => sum + lines(n.slice(1), FONT - 1) * 18 + 4, 0)),
    };
    const rem = unit();
    const screen = { w: window.innerWidth / rem, h: window.innerHeight / rem };
    let menu = screen.h * 0.6;
    try { const r = menuBox && menuBox.getBoundingClientRect(); if (r && r.height > 0) menu = r.top / rem; } catch (e) { /* as it is */ }
    const room = { x0: 12, x1: screen.w - 12, y0: 64, y1: Math.max(64 + box.h, menu - 10) };
    const point = { x: at[0] * screen.w, y: at[1] * screen.h };
    const place = besidePreview(cells, screen, room, box, point, before.current);
    facts.current = "window " + window.innerWidth + " " + window.innerHeight + ", unit " + rem + ", menu from " + Math.round(menu) + ", about " + at.join(" ") + ", put at " + Math.round(place.x) + " " + Math.round(place.y) + ", " + Math.round(box.w) + " by " + Math.round(box.h);
    before.current = { x: place.x - point.x, y: place.y - point.y };
    const color = wrong.length ? NOTE["!"] : "rgba(240, 251, 255, 0.75)";
    // from the nearest point of the box to the place it is about
    const over = place.y + box.h <= point.y, under = place.y >= point.y;
    const from = { x: Math.max(place.x + 10, Math.min(place.x + box.w - 10, point.x)), y: over ? place.y + box.h : under ? place.y : Math.min(point.y, place.y + box.h - 24) };
    if (!over && !under) from.x = point.x < place.x ? place.x : place.x + box.w;
    const dx = point.x - from.x, dy = point.y - from.y, long = Math.hypot(dx, dy);
    const inside = point.x >= place.x && point.x <= place.x + box.w && point.y >= place.y && point.y <= place.y + box.h;
    const line = at[2] || inside || long < 4 || point.y > menu ? null : [
        h("div", { key: "line", style: { pointerEvents: "none", position: "absolute", left: (from.x + point.x - long) / 2 + "rem", top: (from.y + point.y) / 2 - 1 + "rem", width: long + "rem", height: "2rem", backgroundColor: color, transform: "rotate(" + Math.atan2(dy, dx) * 180 / Math.PI + "deg)" } }),
        h("div", { key: "end", style: { pointerEvents: "none", position: "absolute", left: point.x - 5 + "rem", top: point.y - 5 + "rem", width: "10rem", height: "10rem", borderRadius: "5rem", backgroundColor: color } }),
    ];
    return h("div", { style: { position: "absolute", left: "0", top: "0", right: "0", bottom: "0", pointerEvents: "none" } }, line, h("div", {
        ref: put,
        style: {
            pointerEvents: "none", position: "absolute", left: place.x + "rem", ...(over ? { bottom: screen.h - place.y - box.h + "rem" } /* its height is only reckoned: the edge at the line is sure */ : { top: place.y + "rem" }), display: "flex", flexDirection: "column",
            boxSizing: "border-box", width: box.w + "rem", paddingTop: "8rem", paddingBottom: "8rem", paddingLeft: PAD + "rem", paddingRight: PAD + "rem", borderRadius: "8rem", backgroundColor: "rgba(17, 25, 39, 0.9)", color: TEXT, fontSize: FONT + "rem",
            borderWidth: "2rem", borderStyle: "solid", borderColor: wrong.length ? NOTE["!"] : "rgba(240, 251, 255, 0.18)",
        },
    },
        wrong.length ? h("div", { style: { fontSize: FONT + 2 + "rem", fontWeight: "bold", color: NOTE["!"], marginBottom: "4rem" } }, text("Stage3", "Can't build here")) : null,
        wrong.map((n, i) => h("div", { key: "w" + i, style: { flexShrink: 0, lineHeight: "20rem", marginBottom: "4rem", color: TEXT } }, n.slice(1))),
        plan.PlanKind ? h("div", { style: { fontSize: FONT + 1 + "rem", fontWeight: "bold", whiteSpace: "nowrap", color: wrong.length ? SOFT : TEXT, marginBottom: "2rem" } }, plan.PlanKind) : null,
        rows.map((keys, i) => h("div", { key: "r" + i, style: row({ height: "20rem", flexShrink: 0 }) }, keys.map((k) => h("div", { key: k, style: row({ marginRight: "14rem", flexShrink: 0, whiteSpace: "nowrap" }) },
            h("div", { style: { color: SOFT, fontSize: FONT - 1 + "rem", marginRight: "6rem" } }, name(k)), h("div", { style: { color: wrong.length ? SOFT : TEXT } }, plan[k]))))),
        wrong.length ? null : told.map((n, i) => h("div", { key: "t" + i, style: { flexShrink: 0, fontSize: FONT - 1 + "rem", lineHeight: "18rem", marginTop: "4rem", color: NOTE[n[0]] || TEXT } }, n.slice(1)))));
};

// How much smaller the panel has to be on a narrow screen.
const fit = () => {
    try {
        return Math.min(1, window.innerWidth / ((WIDTH + 24) * unit()));
    } catch (e) { return 1; }
};

// The lower part of the screen, above the game's own bar: a strip with the name and four boxes under it.
const Panel = () => {
    const text = useText();
    const active = useValue(active$);
    const page = useValue(page$);
    const aside = useValue(aside$);
    const takesBack = useValue(takesBack$);
    const keys = useValue(keys$);
    // null = as the game needs the place, else what the player last wanted; opened from the button the menu is always unfolded
    const [wanted, setWanted] = React.useState(null);
    const [signs, setSigns] = React.useState(false);
    const first = useValue(guide$);
    const [help, setHelp] = React.useState(false);
    // closed since the menu was opened: with the box ticked it comes back the next time
    const [read, setRead] = React.useState(false);
    React.useEffect(() => { if (!active) { setWanted(null); setHelp(false); setRead(false); setSigns(false); } }, [active]);
    React.useEffect(() => { setWanted((w) => (w === false ? null : w)); }, [aside]);
    // its size is only known once it is there: then it is drawn once more, so that it fits on a narrow screen
    const [, setMeasured] = React.useState(0);
    React.useEffect(() => { if (!active) return undefined; const timer = setTimeout(() => setMeasured((n) => n + 1), 60); return () => clearTimeout(timer); }, [active]);
    React.useEffect(() => { setWanted(null); }, [page]);        // turned to with a key
    if (!active) return null;
    const folded = wanted === null ? aside : wanted;
    const guide = help || (first && !read);
    const closeGuide = () => { setHelp(false); setRead(true); send("guideDone"); };
    const k = fit(), right = onRight(() => send("back"));
    return h("div", { style: { position: "absolute", left: "0", right: "0", bottom: "104rem", display: "flex", flexDirection: "row", justifyContent: "center", pointerEvents: "none" } },
        h("div", { ref: (e) => { menuBox = e; }, onMouseDown: right.onMouseDown, onContextMenu: right.onContextMenu, style: { display: "flex", flexDirection: "column", width: WIDTH + "rem", flexShrink: 0, pointerEvents: "none", transformOrigin: "50% 100%", transform: k < 0.999 ? "scale(" + k + ")" : "none" } },
            guide && !folded ? h(Guide, { text, start: help ? [0, 2, GUIDE.length - 1][page] : 0, onClose: closeGuide }) : null,
            h("div", { style: row({ position: "relative", marginBottom: folded ? "0" : "6rem" }) },
                h("div", { style: { visibility: page === 0 ? "visible" : "hidden" } }, h(Pill, null,
                    h("img", { src: ICON, style: { width: "20rem", height: "20rem", marginLeft: "3rem", marginRight: "7rem" } }),
                    h("div", { style: { fontSize: "14rem", fontWeight: "bold", marginRight: "7rem" } }, text("Title", "Station Maker")))),
                // always at the same place, whatever page is open
                h("div", { style: { position: "absolute", left: LEFT + "rem", top: "0" } }, h(Pill, null, [0, 1, 2].map((p) => h(Key, { key: p, plain: true, icon: PAGE_ICONS[p], label: text("Page" + p, ""), lit: p === page, onClick: () => { setWanted(null); send("turn", p); } })))),
                h("div", { style: { flexGrow: 1 } }),
                h(Pill, { end: true },
                    folded && page === 0 ? h(Build, { text, small: true }) : null,
                    !folded ? h(Key, { plain: true, label: text("GuideKey", "Guide"), lit: guide, onClick: guide ? closeGuide : () => setHelp(true) }) : null,
                    !folded && page === 0 ? h(Key, { plain: true, label: text("Signs", "Settings"), lit: signs, onClick: () => setSigns(!signs) }) : null,
                    !folded ? h(Key, { plain: true, label: text("Report", "Report a problem"), onClick: () => send("report") }) : null,
                    !folded ? h(Key, { plain: true, label: text("Idea", "Suggest an idea"), onClick: () => send("idea") }) : null,
                    !folded ? h(Key, { plain: true, label: text("Keys", "Shortcut: {0}").replace("{0}", keys || text("KeysNone", "none")), onClick: () => send("askKeys") }) : null,
                    h(Key, { plain: true, label: folded ? text("Unfold", "Expand") : text("Fold", "Collapse"), onClick: () => setWanted(!folded) }),
                    !folded ? h("div", { style: { fontSize: "11rem", color: SOFT, marginLeft: "5rem", marginRight: "2rem", whiteSpace: "nowrap" } }, takesBack ? text("Again", "Right-click: one step back") : text("Shut", "Right-click: close")) : null,
                    h(Key, { plain: true, label: "×", onClick: () => send("toggle") }))),
            folded ? null : h("div", { style: { display: "flex", flexDirection: "row", alignItems: "stretch", pointerEvents: "none" } },
                page === 0 ? [h(Looks, { key: "l", text }), h(Choose, { key: "c", text }), h(Options, { key: "o", text, signs }), h(Plan, { key: "p", text })]
                    : [h("div", { key: "gap", style: { width: LEFT + "rem", flexShrink: 0 } }), page === 1 ? h(Tracks, { key: "t", text }) : h(Lines, { key: "r", text })])));
};

// The name, and the keys that do the same.
const useName = (text) => { const keys = useValue(keys$); return text("Title", "Station Maker") + (keys ? " (" + keys + ")" : ""); };

// In a narrow window the game's row of icons at the bottom reaches under the round buttons to its right, and the bulldozer is its last one. Our icon makes
// that row longer, so it stays away as long as there is no room.
let crowded = false;
const crowds = new Set();
const setCrowded = (now) => { if (now === crowded) return; crowded = now; crowds.forEach((f) => f(now)); };
const useCrowded = () => {
    const [now, set] = React.useState(crowded);
    React.useEffect(() => { crowds.add(set); set(crowded); return () => { crowds.delete(set); }; }, []);
    return now;
};
let share = 1.2;        // the room ours takes, in widths of one of the game's icons
const measureBar = (own) => {
    try {
        const middle = own.parentNode, next = own.nextElementSibling, end = middle && middle.nextElementSibling;
        if (!next || !end) return;
        const boxes = (of) => Array.from(of.querySelectorAll("button")).filter((b) => { let p = b; while (p && p !== own && p !== middle) p = p.parentNode; return p !== own; }).map((b) => b.getBoundingClientRect()).filter((r) => r.width > 0);
        const row = boxes(middle), others = boxes(end);
        if (row.length === 0 || others.length === 0) return;
        const size = Math.max.apply(null, row.map((r) => r.width));
        if (!crowded) share = Math.max(1, Math.min(3, (next.getBoundingClientRect().left - own.getBoundingClientRect().left) / size));
        const free = Math.min.apply(null, others.map((r) => r.left)) - Math.max.apply(null, row.map((r) => r.right));
        if (!crowded && free < 0) setCrowded(true);
        else if (crowded && free > share * size + 2) setCrowded(false);
    } catch (e) { /* another version of the game: as it is */ }
};

const MenuButton = () => {
    const text = useText();
    const name = useName(text);
    const active = useValue(active$);
    const shown = useValue(topIcon$);
    if (!shown) return null;
    const onSelect = () => trigger(GROUP, "toggle");
    const button = ui.Button
        ? h(ui.Button, { variant: "floating", tinted: true, src: ICON, selected: active, onSelect })
        : h("button", { onClick: onSelect }, h("img", { src: ICON, style: { width: "100%", height: "100%" } }));
    return ui.Tooltip ? h(ui.Tooltip, { tooltip: name }, button) : button;
};

// The same in the game's bar at the bottom, before its first icon. The game has no place for mods there, so the row of
// icons is given a neighbour: nothing in the row itself is changed, and other mods may add to it as well.
const STRIP = "game-ui/game/components/toolbar/top/toolbar-button-strip/toolbar-button-strip";
const withToolbarButton = (registry) => (Strip) => {
    const find = (path, name) => { try { return registry.get(path, name); } catch (e) { return null; } };
    const Icon = find("game-ui/common/input/button/icon-button.tsx", "IconButton") || ui.Button;
    const theme = find("game-ui/game/themes/transparent-button.module.scss", "classes") || {};
    const classes = find(STRIP + ".module.scss", "classes") || {};
    const className = [classes.buttonNew || classes.button, theme.toggleStates].filter(Boolean).join(" ");
    const size = { width: "var(--toolbarButtonSize)", height: "var(--toolbarButtonSize)" };
    const ToolbarButton = () => {
        const text = useText();
        const name = useName(text);
        const active = useValue(active$);
        const shown = useValue(barIcon$);
        const full = useCrowded();
        const place = React.useRef(null);
        React.useEffect(() => {
            if (!shown) { setCrowded(false); return undefined; }
            const look = () => { if (place.current) measureBar(place.current); };
            const soon = setTimeout(look, 50), timer = setInterval(look, 1000);
            return () => { clearTimeout(soon); clearInterval(timer); };
        }, [shown]);
        if (!shown) return null;
        if (full) return h("div", { ref: place, style: { flexShrink: 0, width: "0" } });
        const onSelect = () => trigger(GROUP, "toggle");
        const button = Icon
            ? h(Icon, { src: TOOLBAR_ICON, theme, className, selected: active, onSelect, focusKey: (window["cs2/input"] || {}).FOCUS_DISABLED })
            : h("button", { onClick: onSelect, style: size }, h("img", { src: TOOLBAR_ICON, style: { width: "100%", height: "100%" } }));
        return h("div", { ref: place, style: { flexShrink: 0, marginRight: "6rem" } },
            ui.Tooltip ? h(ui.Tooltip, { tooltip: name, direction: "up" }, button) : button);
    };
    return (props) => h(React.Fragment, null, h(ToolbarButton), h(Strip, props));
};

// In the game's panel of a selected station (StationTracksSection.cs).
const SECTIONS = "game-ui/game/components/selected-info-panel/";
const withTracks = (registry) => (all) => {
    const Section = registry.get(SECTIONS + "shared-components/info-section/info-section.tsx", "InfoSection");
    const Row = registry.get(SECTIONS + "shared-components/info-row/info-row.tsx", "InfoRow");
    all["StationDisplayProto.StationTracksSection"] = ({ whole, stuck }) => {
        const text = useText();
        return h(Section, { disableFocus: true, tooltip: whole ? text("TracksWholeNote", "") : text("TracksApartNote", "") },
            h(Row, { disableFocus: true, uppercase: true, left: text("TracksOf", "Tracks inside the station"), right: whole ? text("TracksWhole", "Part of the station") : text("TracksApart", "Separate from the station") }),
            h(Row, { disableFocus: true, subRow: true, right: h(Key, { label: whole ? text("TracksPart", "Separate") : text("TracksJoin", "Make part of the station"), onClick: () => send("changeTracks") }) }),
            stuck ? h("div", { style: { padding: "2rem 0 6rem 0", fontSize: "13rem", lineHeight: "17rem", color: "rgba(222, 190, 120, 1)" } }, text("TracksStuck", "A line has no route because trains cannot turn back here. Check that the station has not shifted off or along its tracks.")) : null);
    };
    return all;
};

const register = (registry) => {
    registry.append("GameTopLeft", MenuButton);
    registry.append("Game", Tag);
    registry.append("Game", Panel);
    registry.append("Game", News);
    registry.append("Menu", News);
    try { registry.extend(STRIP + ".tsx", "ToolbarButtonStrip", withToolbarButton(registry)); }
    catch (e) { try { trigger(GROUP, "log", "no button in the bar at the bottom: " + e); } catch (x) { /* the C# side is not there */ } }
    try { registry.extend(SECTIONS + "selected-info-sections/selected-info-sections.tsx", "selectedInfoSectionComponents", withTracks(registry)); }
    catch (e) { try { trigger(GROUP, "log", "nothing about tracks in the panel of a station: " + e); } catch (x) { /* the C# side is not there */ } }
    try { trigger(GROUP, "log", "UI module registered"); } catch (e) { /* the C# side is not there */ }
};

export const hasCSS = false;
export default register;
