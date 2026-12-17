import XCTest
@testable import KodiakCore

final class TickedSetTests: XCTestCase {
    func testNetworkRepairNamesTheSet() {
        XCTAssertEqual(NetworkRepair.setName(Set(NetworkRepair.recommended)), "Default")
        XCTAssertEqual(NetworkRepair.setName(Set(NetworkRepair.steps.map(\.key))), "All")
        XCTAssertEqual(NetworkRepair.setName(["dns"]), "Custom")
        XCTAssertEqual(NetworkRepair.setName([]), "None")
        let tip = NetworkRepair.setTip(["renew", "dns"])
        XCTAssertTrue(tip.hasPrefix("Custom:"))
        XCTAssertTrue(tip.contains("1. Clear the DNS Cache\n2. Get a New Address"))
    }

    func testStartTicksUseSavedOnes() {
        XCTAssertEqual(NetworkRepair.startTicks(nil), Set(NetworkRepair.recommended))
        XCTAssertEqual(NetworkRepair.startTicks(["gone"]), Set(NetworkRepair.recommended))
        XCTAssertEqual(NetworkRepair.startTicks(["proxy", "gone"]), ["proxy"])
    }

    func testSettingsKeepTheTicks() throws {
        var s = AppSettings()
        s.networkRepairSteps = ["dns", "proxy"]
        let back = try JSONDecoder().decode(AppSettings.self, from: JSONEncoder().encode(s))
        XCTAssertEqual(back.networkRepairSteps, ["dns", "proxy"])
    }
}
