import XCTest
@testable import KodiakCore

final class GameModeTests: XCTestCase {
    func look(_ path: String?, covers: Bool = false, desktop: Bool = false, gameApp: Bool = false) -> GameMode.Look {
        GameMode.Look(path: path, coversScreen: covers, isDesktop: desktop, isGameApp: gameApp)
    }

    func testFullScreenAppCountsOnlyWhenOn() {
        let l = look("/Applications/Keynote.app", covers: true)
        XCTAssertEqual(GameMode.gameFor(l, on: true, fullScreen: true, gameStores: true, always: [], never: []), "Keynote")
        XCTAssertNil(GameMode.gameFor(l, on: true, fullScreen: false, gameStores: true, always: [], never: []))
        XCTAssertNil(GameMode.gameFor(l, on: false, fullScreen: true, gameStores: true, always: [], never: []))
    }

    func testGameStoreAndGameCategoryCountInAWindow() {
        let steam = look("/Users/a/Library/Application Support/Steam/steamapps/common/Portal/Portal.app")
        XCTAssertEqual(GameMode.gameFor(steam, on: true, fullScreen: false, gameStores: true, always: [], never: []), "Portal")
        XCTAssertNil(GameMode.gameFor(steam, on: true, fullScreen: false, gameStores: false, always: [], never: []))
        let chess = look("/Applications/Chess.app", gameApp: true)
        XCTAssertEqual(GameMode.gameFor(chess, on: true, fullScreen: false, gameStores: true, always: [], never: []), "Chess")
    }

    func testListsWinAndWildcards() {
        let l = look("/Applications/zoom.us.app", covers: true)
        XCTAssertNil(GameMode.gameFor(l, on: true, fullScreen: true, gameStores: true, always: [], never: ["zoom*"]))
        let w = look("/Applications/Minecraft.app")
        XCTAssertEqual(GameMode.gameFor(w, on: true, fullScreen: true, gameStores: true, always: ["minecraft"], never: []), "Minecraft")
    }

    func testDesktopAndKodiakNeverCount() {
        XCTAssertNil(GameMode.gameFor(look("/System/Library/CoreServices/Finder.app", covers: true, desktop: true),
                                      on: true, fullScreen: true, gameStores: true, always: [], never: []))
        XCTAssertNil(GameMode.gameFor(look("/Applications/Kodiak Cleaner.app", covers: true),
                                      on: true, fullScreen: true, gameStores: true, always: ["*"], never: []))
    }

    func testCleanSortsAndDropsRepeatsAndBadNames() {
        XCTAssertEqual(GameMode.clean(["b.app", "/x/A.app", "B.app", "bad|name", " "]), ["A.app", "b.app"])
        XCTAssertEqual(GameMode.heldText(1), "1 pop-up waited while you played.")
        XCTAssertEqual(GameMode.heldText(3), "3 pop-ups waited while you played.")
    }

    func testAnimationSpeed() {
        XCTAssertEqual(AnimationSpeed.factor("fast"), 0.7)
        XCTAssertEqual(AnimationSpeed.factor("medium"), 1.0)
        XCTAssertEqual(AnimationSpeed.factor("slow"), 1.5)
        XCTAssertEqual(AnimationSpeed.normalize("spring"), "medium")
        XCTAssertEqual(AnimationSpeed.label("slow"), "Slow")
    }

    func testSettingsKeepGameListsOnReset() {
        var s = AppSettings()
        XCTAssertTrue(s.gameMode)
        s.gameModeAlways = ["Doom.app"]
        s.gameModeNever = ["zoom.us.app"]
        s.gameMode = false
        s.animationSpeed = "slow"
        let r = s.reset()
        XCTAssertEqual(r.gameModeAlways, ["Doom.app"])
        XCTAssertEqual(r.gameModeNever, ["zoom.us.app"])
        XCTAssertTrue(r.gameMode)
        XCTAssertEqual(r.animationSpeed, "medium")
    }

    func testCopyLabel() {
        XCTAssertEqual(AppInfo.copyLabel(path: "/Applications/Kodiak Cleaner.app", packaged: true), "Installed")
        XCTAssertEqual(AppInfo.copyLabel(path: "/Users/a/Downloads/Kodiak Cleaner.app", packaged: true), "Portable")
        XCTAssertEqual(AppInfo.copyLabel(path: "/x", packaged: false), "Source")
    }

    func testSameCornersInEveryScheme() {
        let radii = Set(Themes.schemeOrder.compactMap { Themes.schemes[$0].map { "\($0.radius)/\($0.radiusCard)" } })
        XCTAssertEqual(radii, ["10.0/16.0"])
    }
}
