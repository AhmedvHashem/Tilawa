package com.hashem.tilawa.shell

import com.google.common.truth.Truth.assertThat
import com.hashem.tilawa.platform.NowPlayingPanel
import org.junit.Test

class AppRouterTest {

    @Test
    fun perTabStacksStayIndependentAndReselectingTabPopsToRoot() {
        val router = AppRouter()

        router.openHistory()
        router.openSettings()
        assertThat(router.state.value.currentTab).isEqualTo(AppTab.HOME)
        assertThat(router.state.value.currentStack).containsExactly(AppRoute.History, AppRoute.Settings).inOrder()

        router.selectTab(AppTab.RECITERS)
        router.openReciter("mp3quran.net", 51)
        assertThat(router.state.value.currentTab).isEqualTo(AppTab.RECITERS)
        assertThat(router.state.value.currentStack).hasSize(1)

        // Switching back to Home preserves Home's stack
        router.selectTab(AppTab.HOME)
        assertThat(router.state.value.currentStack).containsExactly(AppRoute.History, AppRoute.Settings).inOrder()

        // Re-selecting active Home tab pops only Home to root
        router.selectTab(AppTab.HOME)
        assertThat(router.state.value.currentStack).isEmpty()

        // Reciters tab stack is untouched
        router.selectTab(AppTab.RECITERS)
        assertThat(router.state.value.currentStack).hasSize(1)
    }

    @Test
    fun popBackPrioritizesQueueThenNowPlayingThenRouteStack() {
        val router = AppRouter()
        router.openHistory()
        router.expandNowPlaying()
        router.setPanel(NowPlayingPanel.QUEUE)

        assertThat(router.state.value.canPopBack).isTrue()

        // 1. Closes Queue first
        assertThat(router.popBack()).isTrue()
        assertThat(router.state.value.panel).isNull()
        assertThat(router.state.value.isNowPlayingExpanded).isTrue()

        // 2. Collapses Now Playing next
        assertThat(router.popBack()).isTrue()
        assertThat(router.state.value.isNowPlayingExpanded).isFalse()
        assertThat(router.state.value.currentRoute).isEqualTo(AppRoute.History)

        // 3. Pops route stack next
        assertThat(router.popBack()).isTrue()
        assertThat(router.state.value.currentRoute).isNull()
        assertThat(router.state.value.canPopBack).isFalse()

        // 4. Returns false at root
        assertThat(router.popBack()).isFalse()
    }

    @Test
    fun revisitingReciterDetailProducesUniqueEntryId() {
        val router = AppRouter()

        router.openReciter("mp3quran.net", 51)
        val firstVisit = router.state.value.currentRoute as AppRoute.ReciterDetail

        assertThat(router.popBack()).isTrue()

        router.openReciter("mp3quran.net", 51)
        val secondVisit = router.state.value.currentRoute as AppRoute.ReciterDetail

        assertThat(secondVisit.entryId).isNotEqualTo(firstVisit.entryId)

        // Navigating to a specific recording of the same reciter replaces top with a fresh entryId
        router.openRecording("mp3quran.net", 51, editionId = 53, chapterId = 2)
        val recordingVisit = router.state.value.currentRoute as AppRoute.ReciterDetail
        assertThat(router.state.value.currentStack).hasSize(1)
        assertThat(recordingVisit.entryId).isNotEqualTo(secondVisit.entryId)
        assertThat(recordingVisit.initialEditionId).isEqualTo(53)
        assertThat(recordingVisit.initialChapterId).isEqualTo(2)
    }

    @Test
    fun removeCollectionRoutesCleansAllTabsWithoutTouchingOtherRoutes() {
        val router = AppRouter()

        router.openCollection("col-1")
        router.openHistory()

        router.selectTab(AppTab.LIBRARY)
        router.openCollection("col-1")
        router.openCollection("col-2")

        router.removeCollectionRoutes("col-1")

        assertThat(router.state.value.stacks[AppTab.HOME]).containsExactly(AppRoute.History)
        assertThat(router.state.value.stacks[AppTab.LIBRARY]).containsExactly(AppRoute.Collection("col-2"))
    }

    @Test
    fun twoPaneReplaceFlagKeepsSingleReciterDetail() {
        val router = AppRouter()

        router.selectTab(AppTab.RECITERS)
        router.openReciter("mp3quran.net", 51, replaceDetail = true)
        router.openReciter("mp3quran.net", 118, replaceDetail = true)
        assertThat(router.state.value.currentStack).hasSize(1)
        assertThat((router.state.value.currentRoute as AppRoute.ReciterDetail).reciterId).isEqualTo(118)
    }

    @Test
    fun everyRailPageSelectsItselfAndHasNothingToGoBackTo() {
        val router = AppRouter()

        RailPage.entries.forEach { page ->
            router.openRailPage(page)
            assertThat(router.state.value.railPage).isEqualTo(page)
            assertThat(router.state.value.isRailRoot).isTrue()
        }
    }

    @Test
    fun aPageOpenedOverTheCollectionsGoesBackToThem() {
        val router = AppRouter()

        // A wide tablet shows the first collection without a route for it, so a reciter opens straight over the list.
        router.openRailPage(RailPage.COLLECTIONS)
        assertThat(router.state.value.isCollectionsPage).isTrue()
        router.openReciter("mp3quran.net", 51)
        assertThat(router.state.value.railPage).isEqualTo(RailPage.COLLECTIONS)
        assertThat(router.state.value.isCollectionsPage).isFalse()
        assertThat(router.state.value.isRailRoot).isFalse()
        assertThat(router.popBack()).isTrue()
        assertThat(router.state.value.isCollectionsPage).isTrue()

        // And over a chosen collection.
        router.openCollection("col-1", asRoot = true)
        assertThat(router.state.value.isCollectionsPage).isTrue()
        router.openRecording("mp3quran.net", 51, editionId = 53, chapterId = 2)
        assertThat(router.state.value.isCollectionsPage).isFalse()
        assertThat(router.popBack()).isTrue()
        assertThat(router.state.value.currentRoute).isEqualTo(AppRoute.Collection("col-1"))
        assertThat(router.state.value.isCollectionsPage).isTrue()
    }
}
