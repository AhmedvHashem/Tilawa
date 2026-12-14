import SwiftUI

/// One filter group as Liquid Glass chips; the selected chip is prominent
/// glass. A segmented control below macOS 26. The rarer choices sit in a
/// More menu after the chips, which takes the chosen one's name.
struct FilterChips<Value: Hashable>: View {
    let title: LocalizedStringKey
    let options: [(value: Value, label: String)]
    var more: [(value: Value, label: String)] = []
    @Binding var selection: Value

    var body: some View {
        if #available(macOS 26, *) {
            // Spacing 0 keeps chips from melting together, which bled the
            // selected chip's tint into its neighbour.
            GlassEffectContainer(spacing: 0) {
                HStack(spacing: 6) {
                    ForEach(options.indices, id: \.self) { index in
                        chip(options[index])
                    }
                    if !more.isEmpty {
                        let menu = moreMenu.menuStyle(.button).buttonBorderShape(.capsule)
                        if chosenMore != nil { menu.buttonStyle(.glassProminent) } else { menu.buttonStyle(.glass).tint(nil) }
                    }
                }
            }
            .fixedSize()
            .accessibilityElement(children: .contain)
            .accessibilityLabel(title)
        } else {
            HStack(spacing: 6) {
                Picker(title, selection: $selection) {
                    ForEach(options.indices, id: \.self) { Text(options[$0].label).tag(options[$0].value) }
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                if !more.isEmpty { moreMenu }
            }
            .fixedSize()
        }
    }

    private var chosenMore: (value: Value, label: String)? { more.first { $0.value == selection } }

    private var moreMenu: some View {
        Menu {
            Picker(title, selection: $selection) {
                ForEach(more.indices, id: \.self) { Text(more[$0].label).tag(more[$0].value) }
            }
            .pickerStyle(.inline)
            .labelsHidden()
        } label: {
            Text(chosenMore?.label ?? String(localized: "More"))
        }
        .fixedSize()
        .accessibilityAddTraits(chosenMore != nil ? .isSelected : [])
    }

    @available(macOS 26, *)
    @ViewBuilder
    private func chip(_ option: (value: Value, label: String)) -> some View {
        let isSelected = selection == option.value
        let button = Button(option.label) {
            withAnimation(.snappy(duration: 0.2)) { selection = option.value }
        }
        .buttonBorderShape(.capsule)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        if isSelected { button.buttonStyle(.glassProminent) } else { button.buttonStyle(.glass).tint(nil) }
    }
}

/// An on/off filter in the same glass as `FilterChips`.
struct FilterToggle: View {
    let title: LocalizedStringKey
    let symbol: String
    @Binding var isOn: Bool

    var body: some View {
        if #available(macOS 26, *) {
            let button = Button {
                withAnimation(.snappy(duration: 0.2)) { isOn.toggle() }
            } label: {
                Label(title, systemImage: symbol)
            }
            .buttonBorderShape(.capsule)
            .fixedSize()
            .accessibilityAddTraits(isOn ? .isSelected : [])
            if isOn { button.buttonStyle(.glassProminent) } else { button.buttonStyle(.glass).tint(nil) }
        } else {
            Toggle(isOn: $isOn) { Label(title, systemImage: symbol) }
                .toggleStyle(.button)
                .fixedSize()
        }
    }
}
