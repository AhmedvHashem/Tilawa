package com.hashem.tilawa.features.settings

import android.os.Build
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CenterAlignedTopAppBar
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.nestedscroll.nestedScroll
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.BuildConfig
import com.hashem.tilawa.R
import com.hashem.tilawa.components.LocalDownloads
import com.hashem.tilawa.components.formatBytes
import com.hashem.tilawa.components.StatusBarProtection
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.localizeDigits
import com.hashem.tilawa.platform.AccentChoice
import com.hashem.tilawa.platform.AppPreferences
import com.hashem.tilawa.platform.AppearanceChoice
import com.hashem.tilawa.platform.Diagnostics
import com.hashem.tilawa.platform.LanguageChoice

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SettingsScreen(
    preferences: AppPreferences,
    onBack: () -> Unit,
    onAccentChanged: () -> Unit = {},
    onOpenDownloads: () -> Unit = {},
    showBackButton: Boolean = true,
    modifier: Modifier = Modifier,
) {
    val appearance by preferences.appearance.collectAsStateWithLifecycle()
    val accent by preferences.accent.collectAsStateWithLifecycle()
    val shareDiagnostics by preferences.shareDiagnostics.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val bottomInset = LocalMiniPlayerInset.current

    var currentLanguage by remember { mutableStateOf(preferences.currentLanguage()) }
    val downloads = LocalDownloads.current
    val downloadsState = downloads?.state?.collectAsStateWithLifecycle()?.value
    val downloadLimit by preferences.downloadLimitBytes.collectAsStateWithLifecycle()
    val downloadsOnMobileData by preferences.downloadsOnMobileData.collectAsStateWithLifecycle()
    var showLimitDialog by remember { mutableStateOf(false) }
    var showThemeDialog by remember { mutableStateOf(false) }
    var showLanguageDialog by remember { mutableStateOf(false) }

    val listState = rememberLazyListState()
    val scrollBehavior = TopAppBarDefaults.enterAlwaysScrollBehavior(
        scrollableState = listState,
        canScroll = { listState.canScrollForward || listState.canScrollBackward },
    )

    Scaffold(
        containerColor = MaterialTheme.colorScheme.background,
        contentWindowInsets = WindowInsets(0),
        topBar = {
            val barAlpha = 1f - scrollBehavior.state.collapsedFraction
            CenterAlignedTopAppBar(
                title = { Text(stringResource(R.string.settings_title)) },
                navigationIcon = {
                    if (showBackButton) {
                        IconButton(onClick = onBack) {
                            Icon(
                                imageVector = Icons.AutoMirrored.Rounded.ArrowBack,
                                contentDescription = stringResource(R.string.action_back),
                            )
                        }
                    }
                },
                colors = TopAppBarDefaults.topAppBarColors(
                    containerColor = MaterialTheme.colorScheme.background.copy(alpha = barAlpha),
                    scrolledContainerColor = MaterialTheme.colorScheme.surfaceContainer.copy(alpha = barAlpha),
                ),
                scrollBehavior = scrollBehavior,
            )
        },
        modifier = modifier
            .fillMaxSize()
            .nestedScroll(scrollBehavior.nestedScrollConnection),
    ) { innerPadding ->
        Box(modifier = Modifier.fillMaxSize()) {
            LazyColumn(
                state = listState,
                contentPadding = PaddingValues(
                    top = innerPadding.calculateTopPadding(),
                    bottom = 24.dp + bottomInset,
                ),
                modifier = Modifier.fillMaxSize(),
                ) {
                item(key = "appearance-header") {
                    SettingsSectionHeader(stringResource(R.string.settings_appearance))
                }

                item(key = "theme") {
                    SettingsRow(
                        title = stringResource(R.string.settings_theme),
                        subtitle = stringResource(appearance.titleRes),
                        onClick = { showThemeDialog = true },
                    )
                }

                item(key = "accent") {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(12.dp),
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(horizontal = 20.dp, vertical = 14.dp),
                    ) {
                        Text(
                            text = stringResource(R.string.settings_accent_color),
                            style = MaterialTheme.typography.bodyLarge,
                            modifier = Modifier.weight(1f),
                        )
                        Row(
                            horizontalArrangement = Arrangement.spacedBy(4.dp),
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier.selectableGroup(),
                        ) {
                            AccentChoice.entries.forEach { choice ->
                                AccentSwatch(
                                    choice = choice,
                                    isSelected = accent == choice,
                                    onClick = {
                                        preferences.setAccent(choice)
                                        onAccentChanged()
                                    },
                                )
                            }
                        }
                    }
                }

                item(key = "language-header") {
                    SettingsSectionHeader(stringResource(R.string.settings_language))
                }

                item(key = "app-language") {
                    SettingsRow(
                        title = stringResource(R.string.settings_app_language),
                        subtitle = stringResource(currentLanguage.titleRes),
                        onClick = { showLanguageDialog = true },
                    )
                }

                if (downloads != null && downloadsState != null) {
                    item(key = "storage-header") {
                        SettingsSectionHeader(stringResource(R.string.settings_storage))
                    }
                    item(key = "storage-usage") {
                        // Nothing saved is ever removed to make room, so this only reports.
                        SettingsRow(
                            title = stringResource(
                                R.string.settings_storage_used,
                                formatBytes(downloadsState.savedBytes + downloadsState.partialBytes),
                            ),
                            subtitle = stringResource(
                                R.string.settings_storage_detail,
                                formatBytes(downloadsState.savedBytes),
                                formatBytes(downloadsState.partialBytes),
                                formatBytes(downloads.freeBytes),
                            ),
                            onClick = onOpenDownloads,
                        )
                    }
                    item(key = "storage-limit") {
                        SettingsRow(
                            title = stringResource(R.string.settings_storage_limit),
                            subtitle = if (downloadLimit == 0L) {
                                stringResource(R.string.settings_storage_no_limit)
                            } else {
                                formatBytes(downloadLimit)
                            },
                            onClick = { showLimitDialog = true },
                        )
                    }
                    item(key = "storage-mobile-data") {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(16.dp),
                            modifier = Modifier
                                .fillMaxWidth()
                                .toggleable(
                                    value = downloadsOnMobileData,
                                    role = Role.Switch,
                                    onValueChange = { preferences.setDownloadsOnMobileData(it) },
                                )
                                .padding(horizontal = 20.dp, vertical = 14.dp),
                        ) {
                            Column(modifier = Modifier.weight(1f)) {
                                Text(
                                    text = stringResource(R.string.settings_mobile_data),
                                    style = MaterialTheme.typography.bodyLarge,
                                )
                                Text(
                                    text = stringResource(R.string.settings_mobile_data_summary),
                                    style = MaterialTheme.typography.bodySmall,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    modifier = Modifier.padding(top = 4.dp),
                                )
                            }
                            Switch(
                                checked = downloadsOnMobileData,
                                onCheckedChange = null,
                            )
                        }
                    }
                }

                if (Diagnostics.isAvailable) {
                    item(key = "privacy-header") {
                        SettingsSectionHeader(stringResource(R.string.settings_privacy))
                    }
                    item(key = "privacy-switch") {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(16.dp),
                            modifier = Modifier
                                .fillMaxWidth()
                                .toggleable(
                                    value = shareDiagnostics == true,
                                    role = Role.Switch,
                                    onValueChange = { preferences.setShareDiagnostics(it) },
                                )
                                .padding(horizontal = 20.dp, vertical = 14.dp),
                        ) {
                            Column(modifier = Modifier.weight(1f)) {
                                Text(
                                    text = stringResource(R.string.settings_share_crash_reports),
                                    style = MaterialTheme.typography.bodyLarge,
                                )
                                Text(
                                    text = stringResource(R.string.settings_privacy_summary),
                                    style = MaterialTheme.typography.bodySmall,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    modifier = Modifier.padding(top = 4.dp),
                                )
                            }
                            Switch(
                                checked = shareDiagnostics == true,
                                onCheckedChange = null,
                            )
                        }
                    }
                }

                item(key = "about-header") {
                    SettingsSectionHeader(stringResource(R.string.settings_about))
                }

                item(key = "version") {
                    SettingsRow(
                        title = stringResource(R.string.settings_version),
                        subtitle = BuildConfig.VERSION_NAME.localizeDigits(isArabic),
                        onClick = null,
                    )
                }
            }

            StatusBarProtection(modifier = Modifier.align(Alignment.TopCenter))
        }
    }

    if (showThemeDialog) {
        AlertDialog(
            onDismissRequest = { showThemeDialog = false },
            title = { Text(stringResource(R.string.settings_theme)) },
            text = {
                Column(modifier = Modifier.selectableGroup()) {
                    AppearanceChoice.entries.forEach { choice ->
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier
                                .fillMaxWidth()
                                .heightIn(min = 48.dp)
                                .selectable(
                                    selected = appearance == choice,
                                    role = Role.RadioButton,
                                    onClick = {
                                        preferences.setAppearance(choice)
                                        showThemeDialog = false
                                    },
                                )
                                .padding(horizontal = 4.dp, vertical = 8.dp),
                        ) {
                            RadioButton(
                                selected = appearance == choice,
                                onClick = null,
                            )
                            Text(
                                text = stringResource(choice.titleRes),
                                style = MaterialTheme.typography.bodyLarge,
                                modifier = Modifier.padding(start = 12.dp),
                            )
                        }
                    }
                }
            },
            confirmButton = {
                TextButton(onClick = { showThemeDialog = false }) {
                    Text(stringResource(R.string.action_close))
                }
            },
        )
    }

    if (showLimitDialog) {
        AlertDialog(
            onDismissRequest = { showLimitDialog = false },
            title = { Text(stringResource(R.string.settings_storage_limit)) },
            text = {
                Column(modifier = Modifier.verticalScroll(rememberScrollState()).selectableGroup()) {
                    Text(
                        text = stringResource(R.string.settings_storage_limit_summary),
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        modifier = Modifier.padding(bottom = 8.dp),
                    )
                    STORAGE_LIMITS_GB.forEach { gigabytes ->
                        val bytes = gigabytes * 1_000_000_000L
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier
                                .fillMaxWidth()
                                .heightIn(min = 48.dp)
                                .selectable(
                                    selected = downloadLimit == bytes,
                                    role = Role.RadioButton,
                                    onClick = {
                                        preferences.setDownloadLimitBytes(bytes)
                                        showLimitDialog = false
                                    },
                                )
                                .padding(horizontal = 4.dp, vertical = 8.dp),
                        ) {
                            RadioButton(selected = downloadLimit == bytes, onClick = null)
                            Text(
                                text = if (bytes == 0L) stringResource(R.string.settings_storage_no_limit) else formatBytes(bytes),
                                style = MaterialTheme.typography.bodyLarge,
                                modifier = Modifier.padding(start = 12.dp),
                            )
                        }
                    }
                }
            },
            confirmButton = {
                TextButton(onClick = { showLimitDialog = false }) {
                    Text(stringResource(R.string.action_close))
                }
            },
        )
    }

    if (showLanguageDialog) {
        AlertDialog(
            onDismissRequest = { showLanguageDialog = false },
            title = { Text(stringResource(R.string.settings_app_language)) },
            text = {
                Column(modifier = Modifier.selectableGroup()) {
                    LanguageChoice.entries.forEach { choice ->
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier
                                .fillMaxWidth()
                                .heightIn(min = 48.dp)
                                .selectable(
                                    selected = currentLanguage == choice,
                                    role = Role.RadioButton,
                                    onClick = {
                                        currentLanguage = choice
                                        showLanguageDialog = false
                                        preferences.setLanguage(choice)
                                    },
                                )
                                .padding(horizontal = 4.dp, vertical = 8.dp),
                        ) {
                            RadioButton(
                                selected = currentLanguage == choice,
                                onClick = null,
                            )
                            Text(
                                text = stringResource(choice.titleRes),
                                style = MaterialTheme.typography.bodyLarge,
                                modifier = Modifier.padding(start = 12.dp),
                            )
                        }
                    }
                }
            },
            confirmButton = {
                TextButton(onClick = { showLanguageDialog = false }) {
                    Text(stringResource(R.string.action_close))
                }
            },
        )
    }
}

@Composable
private fun SettingsSectionHeader(title: String) {
    Text(
        text = title,
        style = MaterialTheme.typography.labelLarge,
        fontWeight = FontWeight.SemiBold,
        color = MaterialTheme.colorScheme.primary,
        modifier = Modifier
            .padding(start = 20.dp, end = 20.dp, top = 18.dp, bottom = 6.dp)
            .semantics { heading() },
    )
}

@Composable
private fun SettingsRow(
    title: String,
    subtitle: String,
    onClick: (() -> Unit)?,
) {
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .let { base -> if (onClick != null) base.clickable(onClick = onClick) else base }
            .padding(horizontal = 20.dp, vertical = 14.dp),
    ) {
        Text(
            text = title,
            style = MaterialTheme.typography.bodyLarge,
        )
        Text(
            text = subtitle,
            style = MaterialTheme.typography.bodyMedium,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
    }
}

@Composable
private fun AccentSwatch(
    choice: AccentChoice,
    isSelected: Boolean,
    onClick: () -> Unit,
) {
    val label = stringResource(choice.titleRes)
    val ringColor = MaterialTheme.colorScheme.onSurfaceVariant
    val bgColor = MaterialTheme.colorScheme.background

    Box(
        contentAlignment = Alignment.Center,
        modifier = Modifier
            .size(48.dp)
            .clip(CircleShape)
            .selectable(
                selected = isSelected,
                role = Role.RadioButton,
                onClick = onClick,
            )
            .semantics {
                contentDescription = label
                selected = isSelected
            },
    ) {
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .size(34.dp)
                .clip(CircleShape)
                .then(
                    if (isSelected) {
                        Modifier
                            .border(2.dp, ringColor, CircleShape)
                            .padding(4.dp)
                    } else {
                        Modifier.padding(2.dp)
                    }
                )
                .clip(CircleShape),
        ) {
            Canvas(modifier = Modifier.fillMaxSize()) {
                if (choice == AccentChoice.SYSTEM && Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                    val slices = listOf(
                        Color(0xFF3F5F90),
                        Color(0xFF1B7A5A),
                        Color(0xFF97762B),
                        Color(0xFF8C4A60),
                    )
                    slices.forEachIndexed { idx, color ->
                        drawArc(
                            color = color,
                            startAngle = idx * 90f,
                            sweepAngle = 90f,
                            useCenter = true,
                        )
                    }
                } else {
                    val swatchColor = when (choice) {
                        AccentChoice.SYSTEM -> Color(0xFF3F5F90)
                        AccentChoice.GREEN -> Color(0xFF1B7A5A)
                        AccentChoice.GOLD -> Color(0xFF97762B)
                    }
                    drawCircle(color = swatchColor)
                }
                if (isSelected) {
                    drawCircle(color = bgColor, radius = size.minDimension * 0.14f)
                }
            }
        }
    }
}

private val STORAGE_LIMITS_GB = listOf(0L, 1L, 5L, 10L, 25L, 50L, 100L)
