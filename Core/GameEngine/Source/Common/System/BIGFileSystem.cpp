/*
**	Command & Conquer Generals Zero Hour(tm)
**	Copyright 2025 Electronic Arts Inc.
**
**	This program is free software: you can redistribute it and/or modify
**	it under the terms of the GNU General Public License as published by
**	the Free Software Foundation, either version 3 of the License, or
**	(at your option) any later version.
**
**	This program is distributed in the hope that it will be useful,
**	but WITHOUT ANY WARRANTY; without even the implied warranty of
**	MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
**	GNU General Public License for more details.
**
**	You should have received a copy of the GNU General Public License
**	along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/

////////////////////////////////////////////////////////////////////////////////
//																																						//
//  (c) 2001-2003 Electronic Arts Inc.																				//
//																																						//
////////////////////////////////////////////////////////////////////////////////

//////// BIGFileSystem.cpp ///////////////////////////
// Bryan Cleveland, August 2002
/////////////////////////////////////////////////////////////

#include "PreRTS.h"

#include "Common/BIGFileSystem.h"

#include "Common/AudioAffect.h"
#include "Common/ArchiveFile.h"
#include "Common/file.h"
#include "Common/GameAudio.h"
#include "Common/GameMemory.h"
#include "Common/LocalFileSystem.h"

#if RTS_ZEROHOUR
#include "Common/Registry.h"
#endif

#include "Utility/endian_compat.h"

#include <vector>


static const char BIGFileIdentifier[] = { 'B', 'I', 'G', 'F' };

struct BIGFileHeader {
	char identifier[sizeof(BIGFileIdentifier)];
	UnsignedInt archiveFileSize; // little endian, retail reads it as Int so 2 GB max
	UnsignedInt numFiles; // big endian
	UnsignedInt firstEntryOffset; // big endian
};

struct BIGFileEntryHeader {
	UnsignedInt fileOffset; // big endian
	UnsignedInt fileSize; // big endian
};

static_assert(sizeof(BIGFileHeader) == 16, "Incorrect BIG header size");
static_assert(sizeof(BIGFileEntryHeader) == 8, "Incorrect BIG entry header size");

// Returns the length of the string, or -1 if it is truncated or does not fit the buffer.
static Int readNullTerminatedString(File *fp, char *buffer, Int bufferSize) {
	for (Int i = 0; i < bufferSize; ++i) {
		if (fp->read(buffer + i, 1) != 1) {
			return -1;
		}
		if (buffer[i] == 0) {
			return i;
		}
	}
	return -1;
}

BIGFileSystem::BIGFileSystem() : ArchiveFileSystem() {
}

BIGFileSystem::~BIGFileSystem() {
}

void BIGFileSystem::init() {
	DEBUG_ASSERTCRASH(TheLocalFileSystem != nullptr, ("TheLocalFileSystem must be initialized before TheArchiveFileSystem."));
	if (TheLocalFileSystem == nullptr) {
		return;
	}

	loadArchiveFilesFromDirectory("", "*.big");

	// TheSuperHackers @feature CryoTheRenegade 17/10/2026 Load the -dataDir folders in the listed order.
	// Files in the working directory take priority over those in any -dataDir folder, and earlier folders take priority over later ones.
	if (TheGlobalData != nullptr)
	{
		const std::vector<AsciiString>& dataDirs = TheGlobalData->m_dataDirs;
		for (std::vector<AsciiString>::const_iterator it = dataDirs.begin(); it != dataDirs.end(); ++it)
		{
			if (!loadArchiveFilesFromDirectory(*it, "*.big"))
			{
				DEBUG_LOG(("Data dir '%s' has no .big files. Skipping it.", it->str()));
			}
		}
	}

#if RTS_ZEROHOUR
    // load original Generals assets (fall back to sibling folders if registry InstallPath is stale/missing)
    Bool loadedGenerals = FALSE;
    AsciiString installPath;
    GetStringFromGeneralsRegistry("", "InstallPath", installPath );
    if (!installPath.isEmpty())
      loadedGenerals = loadArchiveFilesFromDirectory(installPath, "*.big");
    if (!loadedGenerals)
      loadedGenerals = loadArchiveFilesFromDirectory("..\\Command and Conquer Generals\\", "*.big");
    if (!loadedGenerals)
      loadedGenerals = loadArchiveFilesFromDirectory("..\\Generals\\", "*.big");
#endif
}

void BIGFileSystem::reset() {
}

void BIGFileSystem::update() {
}

void BIGFileSystem::postProcessLoad() {
}

ArchiveFile * BIGFileSystem::openArchiveFile(const Char *filename) {
	File *fp = TheLocalFileSystem->openFile(filename, File::READ | File::BINARY);
	AsciiString archiveFileName;
	archiveFileName = filename;
	archiveFileName.toLower();
	UnsignedInt archiveFileSize = 0;
	UnsignedInt numLittleFiles = 0;
	BIGFileHeader header;

	DEBUG_LOG(("BIGFileSystem::openArchiveFile - opening BIG file %s", filename));

	if (fp == nullptr) {
		DEBUG_CRASH(("Could not open archive file %s for parsing", filename));
		return nullptr;
	}

	AsciiString asciibuf;
	char buffer[_MAX_PATH];
	if (fp->read(&header, sizeof(header)) != sizeof(header) || memcmp(header.identifier, BIGFileIdentifier, sizeof(BIGFileIdentifier)) != 0) {
		DEBUG_CRASH(("Error reading BIG file header in file %s", filename));
		fp->close();
		fp = nullptr;
		return nullptr;
	}

	archiveFileSize = letoh(header.archiveFileSize);
	numLittleFiles = betoh(header.numFiles);

	DEBUG_LOG(("BIGFileSystem::openArchiveFile - size of archive file is %u bytes", archiveFileSize));

//	char t;

	DEBUG_LOG(("BIGFileSystem::openArchiveFile - %u are contained in archive", numLittleFiles));
//	for (Int i = 0; i < 2; ++i) {
//		t = buffer[i];
//		buffer[i] = buffer[(4-i)-1];
//		buffer[(4-i)-1] = t;
//	}

	// read in each directory listing.
	ArchivedFileInfo fileInfo;
	ArchiveFile *archiveFile = NEW ArchiveFile(filename, AsciiString::TheEmptyString);

	Bool corrupt = FALSE;
	for (UnsignedInt i = 0; i < numLittleFiles; ++i) {
		BIGFileEntryHeader entry;
		if (fp->read(&entry, sizeof(entry)) != sizeof(entry)) {
			corrupt = TRUE;
			break;
		}

		fileInfo.m_archiveFilename = archiveFileName;
		fileInfo.m_offset = betoh(entry.fileOffset);
		fileInfo.m_size = betoh(entry.fileSize);

		// read in the path name of the file.
		const Int pathIndex = readNullTerminatedString(fp, buffer, sizeof(buffer));
		if (pathIndex < 0) {
			corrupt = TRUE;
			break;
		}

		char *leafName = getFileName(buffer);

		fileInfo.m_filename = leafName;
		fileInfo.m_filename.toLower();
		*leafName = 0;

		AsciiString path;
		path = buffer;

		AsciiString debugpath;
		debugpath = path;
		debugpath.concat(fileInfo.m_filename);
//		DEBUG_LOG(("BIGFileSystem::openArchiveFile - adding file %s to archive file %s, file number %d", debugpath.str(), fileInfo.m_archiveFilename.str(), i));

		archiveFile->addFile(path, &fileInfo);
	}

	if (corrupt) {
		DEBUG_CRASH(("Truncated or corrupt directory in BIG file %s", filename));
		delete archiveFile;
		fp->close();
		fp = nullptr;
		return nullptr;
	}

	archiveFile->attachFile(fp);

	// leave fp open as the archive file will be using it.

	return archiveFile;
}

void BIGFileSystem::closeArchiveFile(const Char *filename) {
	// Need to close the specified big file
	ArchiveFileMap::iterator it =  m_archiveFileMap.find(filename);
	if (it == m_archiveFileMap.end()) {
		return;
	}

	if (stricmp(filename, MUSIC_BIG) == 0) {
		// Stop the current audio
		TheAudio->stopAudio(AudioAffect_Music);

		// No need to turn off other audio, as the lookups will just fail.
	}
	DEBUG_ASSERTCRASH(stricmp(filename, MUSIC_BIG) == 0, ("Attempting to close Archive file '%s', need to add code to handle its shutdown correctly.", filename));

	// may need to do some other processing here first.

	delete (it->second);
	m_archiveFileMap.erase(it);
}

void BIGFileSystem::closeAllArchiveFiles() {
}

void BIGFileSystem::closeAllFiles() {
}

Bool BIGFileSystem::loadArchiveFilesFromDirectory(AsciiString dir, AsciiString fileMask, Bool overwrite) {

	FilenameList filenameList;
	TheLocalFileSystem->getFileListInDirectory(dir, "", fileMask, filenameList, TRUE);

	// When overwrite is TRUE, later-inserted archives win; iterate in reverse so earlier
	// alphabetical prefixes (e.g. "!!Patch.gib" before "!Mod.gib") take highest priority.
	std::vector<AsciiString> orderedFiles;
	orderedFiles.reserve(filenameList.size());
	if (overwrite)
	{
		for (FilenameList::const_reverse_iterator rit = filenameList.rbegin(); rit != filenameList.rend(); ++rit)
			orderedFiles.push_back(*rit);
	}
	else
	{
		for (FilenameListIter it = filenameList.begin(); it != filenameList.end(); ++it)
			orderedFiles.push_back(*it);
	}

	Bool actuallyAdded = FALSE;
	for (std::vector<AsciiString>::const_iterator it = orderedFiles.begin(); it != orderedFiles.end(); ++it) {
		if (!overwrite) {
			// Base game archive discovery scans subdirectories recursively; never sweep Mod folders into Vanilla or other Mods.
			AsciiString lowerArchive = *it;
			lowerArchive.toLower();
			const char *p = lowerArchive.str();
			if (_strnicmp(p, "mods\\", 5) == 0 || _strnicmp(p, "mods/", 5) == 0 ||
				_strnicmp(p, "genlaunchermods\\", 16) == 0 || _strnicmp(p, "genlaunchermods/", 16) == 0 ||
				_strnicmp(p, "genlauncher\\", 12) == 0 || _strnicmp(p, "genlauncher/", 12) == 0 ||
				strstr(p, "\\mods\\") != nullptr || strstr(p, "/mods/") != nullptr ||
				strstr(p, "\\genlaunchermods\\") != nullptr || strstr(p, "/genlaunchermods/") != nullptr) {
				continue;
			}
		}
#if RTS_ZEROHOUR
		// TheSuperHackers @bugfix bobtista 18/11/2025 Skip duplicate INIZH.big in Data\INI to prevent CRC mismatches.
		// English, Chinese, and Korean SKUs shipped with two INIZH.big files (one in Run directory, one in Run\Data\INI).
		// The DeleteFile cleanup doesn't work on EA App/Origin installs because the folder is not writable, so we skip loading it instead.
		if (it->endsWithNoCase("Data\\INI\\INIZH.big") || it->endsWithNoCase("Data/INI/INIZH.big")) {
			continue;
		}
#endif

		// An archive that is already loaded is not opened again, which would replace and leak the loaded one.
		// An overwrite still puts its files ahead of the files of the other archives.
		ArchiveFileMap::iterator loaded = m_archiveFileMap.find(*it);
		if (loaded != m_archiveFileMap.end()) {
			if (overwrite) {
				loadIntoDirectoryTree(loaded->second, TRUE);
				actuallyAdded = TRUE;
			}
			continue;
		}

		ArchiveFile *archiveFile = openArchiveFile((*it).str());

		if (archiveFile != nullptr) {
			DEBUG_LOG(("BIGFileSystem::loadArchiveFilesFromDirectory - loading %s into the directory tree.", (*it).str()));
			loadIntoDirectoryTree(archiveFile, overwrite);
			m_archiveFileMap[(*it)] = archiveFile;
			DEBUG_LOG(("BIGFileSystem::loadArchiveFilesFromDirectory - %s inserted into the archive file map.", (*it).str()));
			actuallyAdded = TRUE;
		}
	}

	return actuallyAdded;
}

extern const std::vector<AsciiString>& getExtraModPaths();

void BIGFileSystem::loadMods()
{
	auto loadSingleArchive = [this](const AsciiString& archivePath) {
		ArchiveFile *archiveFile = openArchiveFile(archivePath.str());

		if (archiveFile != nullptr) {
			DEBUG_LOG(("BIGFileSystem::loadMods - loading %s into the directory tree.", archivePath.str()));
			loadIntoDirectoryTree(archiveFile, TRUE);
			m_archiveFileMap[archivePath] = archiveFile;
			DEBUG_LOG(("BIGFileSystem::loadMods - %s inserted into the archive file map.", archivePath.str()));
		}
		else
		{
			DEBUG_LOG(("BIGFileSystem::loadMods - could not openArchiveFile(%s)", archivePath.str()));
		}
	};

	auto loadModDir = [this](const AsciiString& dirPath) {
		Bool retBig = loadArchiveFilesFromDirectory(dirPath, "*.big", TRUE);
		Bool retGib = loadArchiveFilesFromDirectory(dirPath, "*.gib", TRUE);
		MAYBE_UNUSED Bool ret = retBig || retGib;
		(void)ret;
		DEBUG_ASSERTLOG(ret, ("loadArchiveFilesFromDirectory(%s) returned FALSE!", dirPath.str()));
	};

	if (TheGlobalData->m_modBIG.isNotEmpty())
	{
		loadSingleArchive(TheGlobalData->m_modBIG);
	}

	if (TheGlobalData->m_modDir.isNotEmpty())
	{
		loadModDir(TheGlobalData->m_modDir);
	}

	const std::vector<AsciiString>& extraMods = getExtraModPaths();
	for (std::vector<AsciiString>::const_iterator it = extraMods.begin(); it != extraMods.end(); ++it)
	{
		if (it->endsWith("\\") || it->endsWith("/"))
		{
			loadModDir(*it);
		}
		else
		{
			loadSingleArchive(*it);
		}
	}
}
