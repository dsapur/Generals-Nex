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

// FILE: HotKey.cpp /////////////////////////////////////////////////
//-----------------------------------------------------------------------------
//
//                       Electronic Arts Pacific.
//
//                       Confidential Information
//                Copyright (C) 2002 - All Rights Reserved
//
//-----------------------------------------------------------------------------
//
//	created:	Sep 2002
//
//	Filename: 	HotKey.cpp
//
//	author:		Chris Huybregts
//
//	purpose:
//
//-----------------------------------------------------------------------------
///////////////////////////////////////////////////////////////////////////////

//-----------------------------------------------------------------------------
// SYSTEM INCLUDES ////////////////////////////////////////////////////////////
//-----------------------------------------------------------------------------
#include "PreRTS.h"	// This must go first in EVERY cpp file in the GameEngine
//-----------------------------------------------------------------------------
// USER INCLUDES //////////////////////////////////////////////////////////////
//-----------------------------------------------------------------------------
#include "GameClient/HotKey.h"
#include "GameClient/KeyDefs.h"
#include "GameClient/GameWindow.h"
#include "GameClient/GameWindowManager.h"
#include "GameClient/Keyboard.h"
#include "GameClient/GameText.h"
#include "GameClient/ControlBar.h"
#include "GameClient/InGameUI.h"
#include "GameClient/Drawable.h"
#include "GameClient/Mouse.h"
#include "GameClient/View.h"
#include "GameLogic/Object.h"
#include "GameLogic/PartitionManager.h"
#include "GameLogic/TerrainLogic.h"
#include "GameLogic/Module/ContainModule.h"
#include "GameLogic/Module/SpecialPowerModule.h"
#include "Common/ActionManager.h"
#include "Common/AudioEventRTS.h"
#include "Common/MessageStream.h"
#include "Common/Player.h"
#include "Common/PlayerList.h"
#include "Common/SpecialPower.h"
#include <vector>
#include <algorithm>

namespace
{
struct SmartBoardContainer
{
	Object *obj;
	ContainModuleInterface *contain;
	Int remainingSlots;
	Int priorityTier;
};

struct SmartBoardGroup
{
	ObjectID containerID;
	std::vector<ObjectID> passengerIDs;
};

struct SmartCaptureCommand
{
	ObjectID unitID;
	ObjectID targetID;
	Int specialPowerID;
};

static SpecialPowerModuleInterface *findReadyCapturePower( Object *obj )
{
	if( !obj )
		return nullptr;
	SpecialPowerModuleInterface *sp = obj->findSpecialPowerModuleInterface( SPECIAL_INFANTRY_CAPTURE_BUILDING );
	if( !sp )
		sp = obj->findSpecialPowerModuleInterface( SPECIAL_BLACKLOTUS_CAPTURE_BUILDING );
	if( !sp || sp->getPercentReady() < 1.0f || !sp->getSpecialPowerTemplate() )
		return nullptr;
	return sp;
}

static void buildSmartCapturePlan( std::vector<SmartCaptureCommand> &commands )
{
	commands.clear();
	if( !TheInGameUI || !TheActionManager || !ThePartitionManager || !ThePlayerList )
		return;

	Player *localPlayer = ThePlayerList->getLocalPlayer();
	const DrawableList *selected = TheInGameUI->getAllSelectedDrawables();
	if( !localPlayer || !selected || selected->empty() )
		return;

	std::vector<Object *> capturers;
	Coord3D centroid = { 0.0f, 0.0f, 0.0f };
	for( DrawableListCIt it = selected->begin(); it != selected->end(); ++it )
	{
		Drawable *draw = *it;
		Object *obj = draw ? draw->getObject() : nullptr;
		if( !obj || !obj->isLocallyControlled() || obj->isEffectivelyDead() || obj->isContained() )
			continue;
		if( obj->isKindOf( KINDOF_STRUCTURE ) || obj->isKindOf( KINDOF_IMMOBILE ) || obj->isKindOf( KINDOF_IGNORED_IN_GUI ) )
			continue;
		if( !findReadyCapturePower( obj ) )
			continue;
		capturers.push_back( obj );
		if( const Coord3D *pPos = obj->getPosition() )
		{
			centroid.x += pPos->x;
			centroid.y += pPos->y;
			centroid.z += pPos->z;
		}
	}

	if( capturers.empty() )
		return;

	centroid.x /= (Real)capturers.size();
	centroid.y /= (Real)capturers.size();
	centroid.z /= (Real)capturers.size();

	std::vector<Object *> targets;
	ObjectIterator *iter = ThePartitionManager->iterateObjectsInRange( &centroid, 650.0f, FROM_CENTER_2D, nullptr, ITER_SORTED_NEAR_TO_FAR );
	if( iter )
	{
		MemoryPoolObjectHolder holder( iter );
		for( Object *cand = iter->first(); cand; cand = iter->next() )
		{
			if( !cand || cand->isEffectivelyDead() || !cand->isKindOf( KINDOF_STRUCTURE ) )
				continue;
			if( cand->isKindOf( KINDOF_IMMUNE_TO_CAPTURE ) || cand->isKindOf( KINDOF_IGNORED_IN_GUI ) )
				continue;
			if( cand->testStatus( OBJECT_STATUS_UNDER_CONSTRUCTION ) || cand->testStatus( OBJECT_STATUS_SOLD ) )
				continue;
			if( cand->getControllingPlayer() == localPlayer || cand->getRelationship( capturers[0] ) == ALLIES )
				continue;
			targets.push_back( cand );
		}
	}

	if( targets.empty() )
		return;

	std::vector<Bool> targetAssigned( targets.size(), FALSE );
	for( size_t i = 0; i < capturers.size(); ++i )
	{
		Object *unit = capturers[i];
		SpecialPowerModuleInterface *sp = findReadyCapturePower( unit );
		if( !sp || !unit->getPosition() )
			continue;

		Int bestIdx = -1;
		Real bestScore = 1e30f;
		const Coord3D *uPos = unit->getPosition();
		for( size_t t = 0; t < targets.size(); ++t )
		{
			Object *cand = targets[t];
			if( !TheActionManager->canCaptureBuilding( unit, cand, CMD_FROM_PLAYER ) )
				continue;

			const Coord3D *tPos = cand->getPosition();
			if( !tPos )
				continue;
			const Real dx = uPos->x - tPos->x;
			const Real dy = uPos->y - tPos->y;
			// Prefer oil derricks / tech buildings first, and avoid stacking multiple units on the same building if others are free.
			Real tier = cand->isKindOf( KINDOF_TECH_BUILDING ) ? 0.0f : 1.0f;
			if( targetAssigned[t] )
				tier += 2.0f;
			const Real score = tier * 100000000.0f + (dx * dx + dy * dy);
			if( score < bestScore )
			{
				bestScore = score;
				bestIdx = (Int)t;
			}
		}

		if( bestIdx >= 0 )
		{
			targetAssigned[bestIdx] = TRUE;
			SmartCaptureCommand cmd;
			cmd.unitID = unit->getID();
			cmd.targetID = targets[bestIdx]->getID();
			cmd.specialPowerID = sp->getSpecialPowerTemplate()->getID();
			commands.push_back( cmd );
		}
	}
}

static Bool isBoardableContainer( const Object *obj, const ContainModuleInterface *contain )
{
	if( !obj || !contain )
		return FALSE;
	if( contain->isSpecialZeroSlotContainer() || contain->isSpecialOverlordStyleContainer() )
		return FALSE;
	// Infantry in mods like Zero Hour Enhanced use RiderChangeContain for weapon/equipment swaps, not passenger transport.
	if( obj->isKindOf( KINDOF_INFANTRY ) && contain->isRiderChangeContain() )
		return FALSE;
	if( obj->isKindOf( KINDOF_TRANSPORT ) || obj->isKindOf( KINDOF_STRUCTURE ) ||
		contain->isGarrisonable() || contain->isTunnelContain() || contain->isRiderChangeContain() )
	{
		return TRUE;
	}
	return FALSE;
}

static void buildSmartBoardPlan( std::vector<SmartBoardGroup> &groups, std::vector<ObjectID> &savedSelectionIDs )
{
	groups.clear();
	savedSelectionIDs.clear();

	if( !TheInGameUI || !TheActionManager || !ThePartitionManager || !ThePlayerList )
		return;

	Player *localPlayer = ThePlayerList->getLocalPlayer();
	const DrawableList *selected = TheInGameUI->getAllSelectedDrawables();
	if( !localPlayer || !selected || selected->empty() )
		return;

	std::vector<SmartBoardContainer> containers;
	std::vector<Object *> passengers;
	Bool hasInfantryPassenger = FALSE;

	for( DrawableListCIt it = selected->begin(); it != selected->end(); ++it )
	{
		Drawable *draw = *it;
		Object *obj = draw ? draw->getObject() : nullptr;
		if( !obj || !obj->isLocallyControlled() || obj->isEffectivelyDead() )
			continue;
		if( obj->isKindOf( KINDOF_IGNORED_IN_GUI ) || obj->testStatus( OBJECT_STATUS_SOLD ) || obj->testStatus( OBJECT_STATUS_UNDER_CONSTRUCTION ) )
			continue;

		savedSelectionIDs.push_back( obj->getID() );

		ContainModuleInterface *contain = obj->getContain();
		if( isBoardableContainer( obj, contain ) && !obj->isDisabledByType( DISABLED_SUBDUED ) )
		{
			const Int maxCap = contain->getContainMax();
			const Int curUsed = (Int)contain->getContainCount() + contain->getExtraSlotsInUse();
			const Int freeSlots = (maxCap > 0) ? (maxCap - curUsed) : 999;
			if( freeSlots > 0 )
			{
				SmartBoardContainer sc;
				sc.obj = obj;
				sc.contain = contain;
				sc.remainingSlots = freeSlots;
				sc.priorityTier = obj->isKindOf( KINDOF_STRUCTURE ) ? 1 : 0;
				containers.push_back( sc );
			}
		}

		if( !obj->isKindOf( KINDOF_STRUCTURE ) && !obj->isKindOf( KINDOF_IMMOBILE ) && !obj->isContained() )
		{
			if( obj->isKindOf( KINDOF_INFANTRY ) )
				hasInfantryPassenger = TRUE;
			passengers.push_back( obj );
		}
	}

	if( passengers.empty() )
		return;

	// If mixed squad has both carrier units (Humvee/Helix/BattleBus) and regular units/infantry,
	// keep carriers acting as containers rather than trying to board each other.
	const Bool skipCarrierAsPassenger = !containers.empty() || hasInfantryPassenger;

	// Add nearby friendly/garrisonable containers within 650 units around the squad centroid as fallback.
	Coord3D centroid = { 0.0f, 0.0f, 0.0f };
	for( size_t i = 0; i < passengers.size(); ++i )
	{
		const Coord3D *pPos = passengers[i]->getPosition();
		if( pPos )
		{
			centroid.x += pPos->x;
			centroid.y += pPos->y;
			centroid.z += pPos->z;
		}
	}
	centroid.x /= (Real)passengers.size();
	centroid.y /= (Real)passengers.size();
	centroid.z /= (Real)passengers.size();

	ObjectIterator *iter = ThePartitionManager->iterateObjectsInRange( &centroid, 650.0f, FROM_CENTER_2D, nullptr, ITER_SORTED_NEAR_TO_FAR );
	if( iter )
	{
		MemoryPoolObjectHolder holder( iter );
		for( Object *cand = iter->first(); cand; cand = iter->next() )
		{
			if( cand->isEffectivelyDead() || cand->isKindOf( KINDOF_IGNORED_IN_GUI ) )
				continue;
			if( cand->testStatus( OBJECT_STATUS_UNDER_CONSTRUCTION ) || cand->testStatus( OBJECT_STATUS_SOLD ) )
				continue;
			if( cand->isDisabledByType( DISABLED_SUBDUED ) )
				continue;

			ContainModuleInterface *contain = cand->getContain();
			if( !isBoardableContainer( cand, contain ) )
				continue;

			const Int maxCap = contain->getContainMax();
			const Int curUsed = (Int)contain->getContainCount() + contain->getExtraSlotsInUse();
			const Int freeSlots = (maxCap > 0) ? (maxCap - curUsed) : 999;
			if( freeSlots <= 0 )
				continue;

			Bool alreadyInList = FALSE;
			for( size_t c = 0; c < containers.size(); ++c )
			{
				if( containers[c].obj == cand )
				{
					alreadyInList = TRUE;
					break;
				}
			}
			if( alreadyInList )
				continue;

			const Bool sameOwner = (cand->getControllingPlayer() == localPlayer);
			if( !sameOwner && !contain->isGarrisonable() )
				continue;

			Int tier = 5;
			if( sameOwner && !cand->isKindOf( KINDOF_STRUCTURE ) && !contain->isHealContain() )
				tier = 2;
			else if( sameOwner && cand->isKindOf( KINDOF_STRUCTURE ) )
				tier = 3;
			else if( contain->isGarrisonable() )
				tier = 4;

			SmartBoardContainer sc;
			sc.obj = cand;
			sc.contain = contain;
			sc.remainingSlots = freeSlots;
			sc.priorityTier = tier;
			containers.push_back( sc );
		}
	}

	if( containers.empty() )
		return;

	for( size_t i = 0; i < passengers.size(); ++i )
	{
		Object *p = passengers[i];
		if( skipCarrierAsPassenger && isBoardableContainer( p, p->getContain() ) )
			continue;

		Int slotCost = p->getTransportSlotCount();
		if( slotCost <= 0 )
			slotCost = 1;

		const Coord3D *pPos = p->getPosition();
		if( !pPos )
			continue;

		Int bestIdx = -1;
		Real bestScore = 1e30f;
		for( size_t c = 0; c < containers.size(); ++c )
		{
			SmartBoardContainer &sc = containers[c];
			if( sc.obj == p || sc.remainingSlots < slotCost )
				continue;
			if( p->getRelationship( sc.obj ) == ENEMIES )
				continue;
			if( !sc.contain->isValidContainerFor( p, TRUE ) )
				continue;
			if( !TheActionManager->canEnterObject( p, sc.obj, CMD_FROM_PLAYER, CHECK_CAPACITY ) )
				continue;

			const Coord3D *cPos = sc.obj->getPosition();
			if( !cPos )
				continue;
			const Real dx = pPos->x - cPos->x;
			const Real dy = pPos->y - cPos->y;
			const Real score = (Real)sc.priorityTier * 100000000.0f + (dx * dx + dy * dy);
			if( score < bestScore )
			{
				bestScore = score;
				bestIdx = (Int)c;
			}
		}

		if( bestIdx >= 0 )
		{
			containers[bestIdx].remainingSlots -= slotCost;
			const ObjectID cid = containers[bestIdx].obj->getID();
			Bool merged = FALSE;
			for( size_t g = 0; g < groups.size(); ++g )
			{
				if( groups[g].containerID == cid )
				{
					groups[g].passengerIDs.push_back( p->getID() );
					merged = TRUE;
					break;
				}
			}
			if( !merged )
			{
				SmartBoardGroup grp;
				grp.containerID = cid;
				grp.passengerIDs.push_back( p->getID() );
				groups.push_back( grp );
			}
		}
	}

}

static Bool tryExecuteSmartBoardHotkey()
{
	if( !TheMessageStream )
		return FALSE;

	std::vector<SmartCaptureCommand> captureCommands;
	buildSmartCapturePlan( captureCommands );
	if( !captureCommands.empty() )
	{
		for( size_t i = 0; i < captureCommands.size(); ++i )
		{
			GameMessage *capMsg = TheMessageStream->appendMessage( GameMessage::MSG_DO_SPECIAL_POWER_AT_OBJECT );
			capMsg->appendIntegerArgument( captureCommands[i].specialPowerID );
			capMsg->appendObjectIDArgument( captureCommands[i].targetID );
			capMsg->appendIntegerArgument( 0 );
			capMsg->appendObjectIDArgument( captureCommands[i].unitID );
		}

		AudioEventRTS buttonClick( "GUIClick" );
		if( TheAudio )
			TheAudio->addAudioEvent( &buttonClick );

		return TRUE;
	}

	std::vector<SmartBoardGroup> groups;
	std::vector<ObjectID> savedSelectionIDs;
	buildSmartBoardPlan( groups, savedSelectionIDs );
	if( groups.empty() )
		return FALSE;

	for( size_t g = 0; g < groups.size(); ++g )
	{
		GameMessage *selBatch = TheMessageStream->appendMessage( GameMessage::MSG_CREATE_SELECTED_GROUP_NO_SOUND );
		selBatch->appendBooleanArgument( TRUE );
		for( size_t k = 0; k < groups[g].passengerIDs.size(); ++k )
			selBatch->appendObjectIDArgument( groups[g].passengerIDs[k] );

		GameMessage *enterMsg = TheMessageStream->appendMessage( GameMessage::MSG_ENTER );
		enterMsg->appendObjectIDArgument( INVALID_ID );
		enterMsg->appendObjectIDArgument( groups[g].containerID );
	}

	GameMessage *restoreSel = TheMessageStream->appendMessage( GameMessage::MSG_CREATE_SELECTED_GROUP_NO_SOUND );
	restoreSel->appendBooleanArgument( TRUE );
	for( size_t s = 0; s < savedSelectionIDs.size(); ++s )
		restoreSel->appendObjectIDArgument( savedSelectionIDs[s] );

	AudioEventRTS buttonClick( "GUIClick" );
	if( TheAudio )
		TheAudio->addAudioEvent( &buttonClick );

	return TRUE;
}
}

extern void markObjectReverseMove( ObjectID id, const Coord3D &goalPos, UnsignedInt durationFrames );

static Bool s_awaitingReverseTarget = FALSE;
static Bool s_swallowReverseLeftUp = FALSE;
static Bool s_swallowReverseRightUp = FALSE;

static Bool hasSelectedReverseVehicle()
{
	if( !TheInGameUI || TheInGameUI->getSelectCount() <= 0 || !TheInGameUI->areSelectedObjectsControllable() )
		return FALSE;
	const DrawableList *selected = TheInGameUI->getAllSelectedDrawables();
	if( !selected ) return FALSE;
	for( DrawableListCIt it = selected->begin(); it != selected->end(); ++it )
	{
		Drawable *draw = *it;
		Object *obj = draw ? draw->getObject() : nullptr;
		if( !obj || !obj->isLocallyControlled() || obj->isEffectivelyDead() || obj->isContained() )
			continue;
		if( obj->isKindOf( KINDOF_VEHICLE ) && !obj->isKindOf( KINDOF_AIRCRAFT ) &&
			!obj->isKindOf( KINDOF_STRUCTURE ) && !obj->isKindOf( KINDOF_IMMOBILE ) &&
			!obj->isKindOf( KINDOF_IGNORED_IN_GUI ) )
		{
			return TRUE;
		}
	}
	return FALSE;
}

static Bool tryExecuteReverseMoveToPoint( const Coord3D &targetPos )
{
	if( !TheInGameUI || !TheMessageStream )
		return FALSE;

	const DrawableList *selected = TheInGameUI->getAllSelectedDrawables();
	if( !selected || selected->empty() )
		return FALSE;

	std::vector<Object *> vehicles;
	std::vector<Object *> infantry;
	std::vector<ObjectID> savedSelectionIDs;
	Coord3D vehCentroid = { 0.0f, 0.0f, 0.0f };

	for( DrawableListCIt it = selected->begin(); it != selected->end(); ++it )
	{
		Drawable *draw = *it;
		Object *obj = draw ? draw->getObject() : nullptr;
		if( !obj || !obj->isLocallyControlled() || obj->isEffectivelyDead() || obj->isContained() )
			continue;
		if( obj->isKindOf( KINDOF_STRUCTURE ) || obj->isKindOf( KINDOF_IMMOBILE ) || obj->isKindOf( KINDOF_IGNORED_IN_GUI ) )
			continue;
		if( obj->isKindOf( KINDOF_AIRCRAFT ) )
			continue;

		savedSelectionIDs.push_back( obj->getID() );
		if( obj->isKindOf( KINDOF_VEHICLE ) )
		{
			vehicles.push_back( obj );
			if( const Coord3D *p = obj->getPosition() )
			{
				vehCentroid.x += p->x;
				vehCentroid.y += p->y;
				vehCentroid.z += p->z;
			}
		}
		else if( obj->isKindOf( KINDOF_INFANTRY ) )
		{
			infantry.push_back( obj );
		}
	}

	if( vehicles.empty() )
		return FALSE;

	vehCentroid.x /= (Real)vehicles.size();
	vehCentroid.y /= (Real)vehicles.size();
	vehCentroid.z /= (Real)vehicles.size();

	const Real deltaX = targetPos.x - vehCentroid.x;
	const Real deltaY = targetPos.y - vehCentroid.y;

	Region3D mapExtent;
	Bool hasExtent = FALSE;
	if( TheTerrainLogic )
	{
		TheTerrainLogic->getExtent( &mapExtent );
		hasExtent = TRUE;
	}

	auto clampToMap = [&]( Coord3D &p )
	{
		if( hasExtent )
		{
			if( p.x < mapExtent.lo.x + 20.0f ) p.x = mapExtent.lo.x + 20.0f;
			if( p.x > mapExtent.hi.x - 20.0f ) p.x = mapExtent.hi.x - 20.0f;
			if( p.y < mapExtent.lo.y + 20.0f ) p.y = mapExtent.lo.y + 20.0f;
			if( p.y > mapExtent.hi.y - 20.0f ) p.y = mapExtent.hi.y - 20.0f;
		}
		if( TheTerrainLogic )
			p.z = TheTerrainLogic->getGroundHeight( p.x, p.y );
	};

	for( size_t i = 0; i < vehicles.size(); ++i )
	{
		Object *v = vehicles[i];
		const Coord3D *pos = v->getPosition();
		if( !pos ) continue;

		Coord3D goal = *pos;
		goal.x += deltaX;
		goal.y += deltaY;
		clampToMap( goal );

		markObjectReverseMove( v->getID(), goal, LOGICFRAMES_PER_SECOND * 15 );

		GameMessage *selOne = TheMessageStream->appendMessage( GameMessage::MSG_CREATE_SELECTED_GROUP_NO_SOUND );
		selOne->appendBooleanArgument( TRUE );
		selOne->appendObjectIDArgument( v->getID() );

		GameMessage *moveMsg = TheMessageStream->appendMessage( GameMessage::MSG_DO_MOVETO );
		moveMsg->appendLocationArgument( goal );
	}

	// Mixed selection: infantry move normally to the clicked location with the squad.
	if( !infantry.empty() )
	{
		Coord3D infGoal = targetPos;
		clampToMap( infGoal );

		GameMessage *selInf = TheMessageStream->appendMessage( GameMessage::MSG_CREATE_SELECTED_GROUP_NO_SOUND );
		selInf->appendBooleanArgument( TRUE );
		for( size_t i = 0; i < infantry.size(); ++i )
			selInf->appendObjectIDArgument( infantry[i]->getID() );

		GameMessage *moveInf = TheMessageStream->appendMessage( GameMessage::MSG_DO_MOVETO );
		moveInf->appendLocationArgument( infGoal );
	}

	GameMessage *restoreSel = TheMessageStream->appendMessage( GameMessage::MSG_CREATE_SELECTED_GROUP_NO_SOUND );
	restoreSel->appendBooleanArgument( TRUE );
	for( size_t s = 0; s < savedSelectionIDs.size(); ++s )
		restoreSel->appendObjectIDArgument( savedSelectionIDs[s] );

	AudioEventRTS buttonClick( "GUIClick" );
	if( TheAudio )
		TheAudio->addAudioEvent( &buttonClick );

	return TRUE;
}

Bool canExecuteSmartBoardHotkey()
{
	if( !TheInGameUI || TheInGameUI->getSelectCount() <= 0 || !TheInGameUI->areSelectedObjectsControllable() )
		return FALSE;

	std::vector<SmartCaptureCommand> captureCommands;
	buildSmartCapturePlan( captureCommands );
	if( !captureCommands.empty() )
		return TRUE;

	std::vector<SmartBoardGroup> groups;
	std::vector<ObjectID> savedSelectionIDs;
	buildSmartBoardPlan( groups, savedSelectionIDs );
	return !groups.empty();
}
//-----------------------------------------------------------------------------
// DEFINES ////////////////////////////////////////////////////////////////////
//-----------------------------------------------------------------------------

//-----------------------------------------------------------------------------
// PUBLIC FUNCTIONS ///////////////////////////////////////////////////////////
//-----------------------------------------------------------------------------

//-----------------------------------------------------------------------------
GameMessageDisposition HotKeyTranslator::translateGameMessage(const GameMessage *msg)
{
	GameMessageDisposition disp = KEEP_MESSAGE;
	GameMessage::Type t = msg->getType();

	if( s_swallowReverseLeftUp && t == GameMessage::MSG_RAW_MOUSE_LEFT_BUTTON_UP )
	{
		s_swallowReverseLeftUp = FALSE;
		return DESTROY_MESSAGE;
	}
	if( s_swallowReverseRightUp && t == GameMessage::MSG_RAW_MOUSE_RIGHT_BUTTON_UP )
	{
		s_swallowReverseRightUp = FALSE;
		return DESTROY_MESSAGE;
	}
	if( s_awaitingReverseTarget )
	{
		if( t == GameMessage::MSG_RAW_MOUSE_LEFT_BUTTON_DOWN && TheTacticalView )
		{
			ICoord2D mousePos = msg->getArgument( 0 )->pixel;
			Coord3D worldPos;
			TheTacticalView->screenToTerrain( &mousePos, &worldPos );
			s_awaitingReverseTarget = FALSE;
			s_swallowReverseLeftUp = TRUE;
			if( TheMouse )
				TheMouse->setCursor( Mouse::ARROW );
			tryExecuteReverseMoveToPoint( worldPos );
			return DESTROY_MESSAGE;
		}
		if( t == GameMessage::MSG_RAW_MOUSE_RIGHT_BUTTON_DOWN )
		{
			s_awaitingReverseTarget = FALSE;
			s_swallowReverseRightUp = TRUE;
			if( TheMouse )
				TheMouse->setCursor( Mouse::ARROW );
			return DESTROY_MESSAGE;
		}
		if( t == GameMessage::MSG_RAW_KEY_UP && (KeyDefType)msg->getArgument( 0 )->integer == KEY_ESC )
		{
			s_awaitingReverseTarget = FALSE;
			if( TheMouse )
				TheMouse->setCursor( Mouse::ARROW );
			return DESTROY_MESSAGE;
		}
	}

	if ( t == GameMessage::MSG_RAW_KEY_UP)
	{
		const KeyDefType key = (KeyDefType)msg->getArgument(0)->integer;
		const KeyState keyState = (KeyState)msg->getArgument(1)->integer;
		if( keyState & KEY_STATE_MODIFIERS )
			return disp;

		WideChar printableKey = TheKeyboard->getPrintableKey(key, 0);
		UnicodeString uKey;
		uKey.concat(printableKey);
		AsciiString aKey;
		aKey.translate(uKey);
		if( aKey.compareNoCase("e") == 0 &&
			TheInGameUI &&
			TheInGameUI->getSelectCount() > 0 &&
			TheInGameUI->areSelectedObjectsControllable() &&
			tryExecuteSmartBoardHotkey() )
		{
			disp = DESTROY_MESSAGE;
		}
		else if(TheHotKeyManager && TheHotKeyManager->executeHotKey(aKey))
		{
			disp = DESTROY_MESSAGE;
		}
		else if( aKey.compareNoCase("r") == 0 &&
				 hasSelectedReverseVehicle() )
		{
			s_awaitingReverseTarget = !s_awaitingReverseTarget;
			if( TheMouse )
				TheMouse->setCursor( s_awaitingReverseTarget ? Mouse::MOVETO : Mouse::ARROW );
			if( s_awaitingReverseTarget && TheInGameUI )
				TheInGameUI->message( UnicodeString( L"\u5012\u8f66\u6a21\u5f0f\uff1a\u5de6\u952e\u70b9\u51fb\u540e\u9000\u76ee\u6807\u4f4d\u7f6e\uff08\u53f3\u952e/Esc \u53d6\u6d88\uff09" ) );
			AudioEventRTS buttonClick("GUIClick");
			if( TheAudio )
				TheAudio->addAudioEvent( &buttonClick );
			disp = DESTROY_MESSAGE;
		}
		else if( aKey.compareNoCase("a") == 0 &&
				 TheInGameUI && TheControlBar &&
				 TheInGameUI->getSelectCount() > 0 &&
				 TheInGameUI->areSelectedObjectsControllable() )
		{
			Bool hasMobileUnit = FALSE;
			const DrawableList *selected = TheInGameUI->getAllSelectedDrawables();
			for( DrawableListCIt it = selected->begin(); it != selected->end(); ++it )
			{
				const Drawable *draw = *it;
				const Object *obj = draw ? draw->getObject() : nullptr;
				if( obj && !obj->isKindOf(KINDOF_STRUCTURE) )
				{
					hasMobileUnit = TRUE;
					break;
				}
			}

			if( hasMobileUnit )
			{
				const CommandButton *attackMoveBtn = TheControlBar->findAttackMoveCommandButton();
				if( attackMoveBtn )
				{
					TheInGameUI->placeBuildAvailable( nullptr, nullptr );
					TheInGameUI->setGUICommand( attackMoveBtn );
					AudioEventRTS buttonClick("GUIClick");
					if( TheAudio )
						TheAudio->addAudioEvent( &buttonClick );
					disp = DESTROY_MESSAGE;
				}
			}
		}
	}
	return disp;
}

//-----------------------------------------------------------------------------
HotKey::HotKey()
{
	m_win = nullptr;
	m_key.clear();
}

//-----------------------------------------------------------------------------
HotKeyManager::HotKeyManager()
{

}

//-----------------------------------------------------------------------------
HotKeyManager::~HotKeyManager()
{
	m_hotKeyMap.clear();
}

//-----------------------------------------------------------------------------
void HotKeyManager::init()
{
	m_hotKeyMap.clear();
}

//-----------------------------------------------------------------------------
void HotKeyManager::reset()
{
	m_hotKeyMap.clear();
}

//-----------------------------------------------------------------------------
void HotKeyManager::addHotKey( GameWindow *win, const AsciiString& keyIn)
{
	AsciiString key = keyIn;
	key.toLower();
	HotKeyMap::iterator it = m_hotKeyMap.find(key);
	if( it != m_hotKeyMap.end() )
	{
		DEBUG_CRASH(("Hotkey %s is already mapped to window %s, current window is %s", key.str(), it->second.m_win->winGetInstanceData()->m_decoratedNameString.str(), win->winGetInstanceData()->m_decoratedNameString.str()));
		return;
	}
	HotKey newHK;
	newHK.m_key.set(key);
	newHK.m_win = win;
	m_hotKeyMap[key] = newHK;
}

//-----------------------------------------------------------------------------
Bool HotKeyManager::executeHotKey( const AsciiString& keyIn )
{
	AsciiString key = keyIn;
	key.toLower();
	HotKeyMap::iterator it = m_hotKeyMap.find(key);
	if( it == m_hotKeyMap.end() )
		return FALSE;
	GameWindow *win = it->second.m_win;
	if( !win )
		return FALSE;
	if( !BitIsSet( win->winGetStatus(), WIN_STATUS_HIDDEN ) )
	{
		if( BitIsSet( win->winGetStatus(), WIN_STATUS_ENABLED ) )
 		{
 			TheWindowManager->winSendSystemMsg( win->winGetParent(), GBM_SELECTED, (WindowMsgData)win, win->winGetWindowId() );

 			// here we make the same click sound that the GUI uses when you click a button
 			AudioEventRTS buttonClick("GUIClick");

 			if( TheAudio )
 			{
 				TheAudio->addAudioEvent( &buttonClick );
 			}
			return TRUE;
 		}

		AudioEventRTS disabledClick( "GUIClickDisabled" );
		if( TheAudio )
		{
			TheAudio->addAudioEvent( &disabledClick );
		}
	}
	return FALSE;
}

//-----------------------------------------------------------------------------
AsciiString HotKeyManager::searchHotKey( const AsciiString& label)
{
	return searchHotKey(TheGameText->fetch(label));
}

//-----------------------------------------------------------------------------
AsciiString HotKeyManager::searchHotKey( const UnicodeString& uStr )
{
	if(uStr.isEmpty())
		return AsciiString::TheEmptyString;

	const WideChar *marker = (const WideChar *)uStr.str();
	while (marker && *marker)
	{
		if (*marker == L'&')
		{
			// found a '&' - now look for the next char
			UnicodeString tmp = UnicodeString::TheEmptyString;
			tmp.concat(*(marker+1));
			AsciiString retStr;
			retStr.translate(tmp);
			return retStr;
		}
		marker++;
	}
	return AsciiString::TheEmptyString;
}

//-----------------------------------------------------------------------------
HotKeyManager *TheHotKeyManager = nullptr;

//-----------------------------------------------------------------------------
// PRIVATE FUNCTIONS //////////////////////////////////////////////////////////
//-----------------------------------------------------------------------------

